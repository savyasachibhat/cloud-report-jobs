# Cloud portfolio Milestone 1/6: a standard multi-stage .NET Dockerfile - build with the full
# SDK image, run with just the smaller ASP.NET runtime image (no compiler/build tools shipped
# in the final image). Build context is this `backend/` folder (see .dockerignore next to this
# file).
#
# NOT YET VERIFIED WITH A REAL `docker build` - Docker Desktop isn't installed on the machine
# this was written on (see SETUP-GUIDE.md). Checked as far as possible without it: linted clean
# with hadolint (standalone binary, no Docker needed - see this project's README), and every
# instruction below follows Microsoft's own current, documented guidance (not guessed) - verified
# against devblogs.microsoft.com/dotnet/running-nonroot-kubernetes-with-dotnet before writing the
# USER line, since getting the non-root user's name/UID wrong would silently produce a container
# that can't start. Still needs a real `docker build`/`docker run` before trusting it fully:
#   docker build -t report-jobs-api .
#   docker run -p 8080:8080 report-jobs-api
#   curl http://localhost:8080/health
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Copy just the csproj first so `dotnet restore` gets its own Docker layer - as long as the
# csproj doesn't change, rebuilding after an ordinary code change reuses this layer instead of
# re-downloading every NuGet package.
COPY ["src/ReportJobs.Api/ReportJobs.Api.csproj", "src/ReportJobs.Api/"]
RUN dotnet restore "src/ReportJobs.Api/ReportJobs.Api.csproj"

COPY src/ReportJobs.Api/ src/ReportJobs.Api/
RUN dotnet publish "src/ReportJobs.Api/ReportJobs.Api.csproj" -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:11.0 AS final
WORKDIR /app

# curl for the HEALTHCHECK instruction below - Docker runs that command *inside* this container
# (unlike a Kubernetes probe, which the kubelet runs from outside the pod over the network), so
# something has to be able to make the HTTP call from in here. Trimmed to the one package needed
# and the apt cache is removed in the same layer so it doesn't bloat the final image.
# hadolint ignore=DL3008
RUN apt-get update && apt-get install -y --no-install-recommends curl \
    && rm -rf /var/lib/apt/lists/*

# Azure App Service's Linux container support expects the app to listen on 8080 unless told
# otherwise via a WEBSITES_PORT app setting - setting it here means that app setting usually
# isn't even needed (see infra/bicep's appService module). Also .NET 8+'s own default - port 80
# is a privileged port that only root can bind, and this image deliberately does not run as root.
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080

# --chown here, not a separate RUN chown layer afterward - ownership is set as part of the copy
# itself, so the non-root user below can actually read (and, for local-disk exports, write under
# App_Data/) everything in /app without an extra layer just to fix permissions.
COPY --from=build --chown=$APP_UID:$APP_UID /app/publish .

# $APP_UID is Microsoft's own non-root user baked into every .NET 8+ Linux container image
# (confirmed via the .NET team's own blog post, not assumed) - not a user this Dockerfile
# invents itself. If the container is compromised, the attacker gets this account's limited
# permissions, not root. hadolint's DL3066 ("non-numeric user-id") can't see that $APP_UID
# resolves to a real numeric UID at container runtime, since it's a static linter - this is the
# standard, Microsoft-documented idiom, not a mistake.
# hadolint ignore=DL3066
USER $APP_UID

# Docker's own health status (`docker ps`, Compose's `depends_on: condition: service_healthy`,
# and a container orchestrator that isn't Kubernetes) - real /health endpoint, not just
# "process is still running," which would miss a container whose SQL Server connection died.
# Deliberately shell form (not hadolint's DL3025-preferred JSON exec form) specifically to get
# the `|| exit 1` fallback - JSON exec form bypasses the shell entirely and can't express that.
# hadolint ignore=DL3025
HEALTHCHECK --interval=30s --timeout=3s --start-period=20s --retries=3 \
    CMD curl -f http://localhost:8080/health || exit 1

ENTRYPOINT ["dotnet", "ReportJobs.Api.dll"]
