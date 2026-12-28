# Cloud portfolio Milestone 6: multi-stage build - compile the Angular app with Node (never
# shipped in the final image), serve the static output with nginx (small, no Node runtime at
# all in the final image). Build context is this `frontend/` folder (see .dockerignore).
#
# NOT YET VERIFIED WITH A REAL `docker build` - same constraint as backend/Dockerfile (no Docker
# on the machine this was written on). The Angular build itself (`npm run build -- --configuration
# container`) WAS verified for real, directly, on this machine with the installed Node/npm - the
# only genuinely untested part is the container packaging around it, and nginx serving the result:
#   docker build -t report-jobs-frontend .
#   docker run -p 8081:8080 report-jobs-frontend
FROM node:26-alpine AS build
WORKDIR /app

# Same npm-ci-with-only-package-files-first trick as the backend's csproj-first restore - the
# dependency layer is only invalidated when package-lock.json actually changes, not on every
# source edit.
COPY package.json package-lock.json ./
RUN npm ci

COPY . .
# The "container" configuration (angular.json) swaps in environment.container.ts - a relative
# /api base URL instead of http://localhost:5611, since this build is served behind the nginx
# reverse proxy below, not opened directly against a known backend host:port. Verified for real
# on this machine: `npm run build -- --configuration container` succeeds and the output bundle
# actually contains `apiBaseUrl:"/api"`, not the dev default.
RUN npm run build -- --configuration container

FROM nginx:1.27-alpine AS final

# The official nginx image's *worker* processes already drop to a non-root `nginx` user by
# default, but the *master* process itself still starts as root (it needs root to bind port 80
# - checked this directly rather than assuming the whole image is non-root out of the box, since
# that assumption would have been wrong). Since this app listens on 8080 (not the privileged
# port 80) there's no reason the master process needs root either, so it's made fully non-root
# here: ownership of every directory nginx writes to at runtime (the static files, its cache,
# its pid file) is handed to the existing `nginx` user, and the `user nginx;` directive in the
# main config is commented out - leaving it in while actually running as non-root just produces
# a harmless but noisy startup warning ("the 'user' directive makes sense only if the master
# process runs with super-user privileges"), a well-documented nginx gotcha, not invented here.
COPY nginx.conf /etc/nginx/conf.d/default.conf
COPY --from=build /app/dist/frontend/browser /usr/share/nginx/html

RUN chown -R nginx:nginx /usr/share/nginx/html /var/cache/nginx \
    && touch /var/run/nginx.pid && chown nginx:nginx /var/run/nginx.pid \
    && sed -i 's/^user *nginx;/#user  nginx;/' /etc/nginx/nginx.conf

# hadolint ignore=DL3066
USER nginx
EXPOSE 8080

# Deliberately shell form (not JSON exec form), for the same `|| exit 1` reason as the backend
# Dockerfile - JSON exec form can't express that fallback.
# hadolint ignore=DL3025
HEALTHCHECK --interval=30s --timeout=3s --start-period=10s --retries=3 \
    CMD wget -q -O- http://localhost:8080/ || exit 1
