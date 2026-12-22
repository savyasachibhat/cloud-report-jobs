# Cloud portfolio Milestone 1/6: a standard multi-stage .NET Dockerfile - build with the full
# SDK image, run with just the smaller ASP.NET runtime image (no compiler/build tools shipped
# in the final image). Build context is this `backend/` folder (see .dockerignore next to this
# file).
#
# NOT YET VERIFIED WITH A REAL `docker build` - Docker Desktop isn't installed on the machine
# this was written on (see SETUP-GUIDE.md). This follows the standard, well-documented
# Microsoft-recommended pattern for a .NET Web API, but test it for real before deploying:
#   docker build -t report-jobs-api .
#   docker run -p 8080:8080 report-jobs-api
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Copy just the csproj first so `dotnet restore` gets its own Docker layer - as long as the
# csproj doesn't change, rebuilding after an ordinary code change reuses this layer instead of
# re-downloading every NuGet package.
COPY ["src/ReportJobs.Api/ReportJobs.Api.csproj", "src/ReportJobs.Api/"]
RUN dotnet restore "src/ReportJobs.Api/ReportJobs.Api.csproj"

COPY src/ReportJobs.Api/ src/ReportJobs.Api/
RUN dotnet publish "src/ReportJobs.Api/ReportJobs.Api.csproj" -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app

# Azure App Service's Linux container support expects the app to listen on 8080 unless told
# otherwise via a WEBSITES_PORT app setting - setting it here means that app setting usually
# isn't even needed (see infra/bicep's appService module).
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080

COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "ReportJobs.Api.dll"]
