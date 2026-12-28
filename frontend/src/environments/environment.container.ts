// Used only by the "container" Angular build configuration (see angular.json's fileReplacements)
// - the Docker/Kubernetes path (cloud portfolio Milestone 6), not the existing Azure Static Web
// Apps path from Milestone 1 (which still uses the default environment.ts/production config,
// deliberately left untouched here to avoid changing already-planned, already-documented
// behavior for a milestone this change isn't about).
//
// A relative path instead of an absolute host:port - this build is served by nginx (see
// ../../nginx.conf), which reverse-proxies /api/* to the backend container by its Docker/
// Kubernetes Service name instead of a real hostname the browser could resolve on its own.
export const environment = {
  apiBaseUrl: '/api',
};
