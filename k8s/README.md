# Kubernetes manifests — cloud portfolio Milestone 6

**Status: written, syntax-checked, not yet applied to a real cluster.** No cluster was available
on the machine this was written on (no Docker, so no `kind`/`minikube` either, and no Azure
account yet for a real AKS cluster) - see the main README's "Cloud portfolio additions" table and
`SETUP-GUIDE.md` for the plan to actually run this.

Checked as far as possible without a cluster:
- `kubeconform` - a standalone, genuinely cluster-independent schema validator (it bundles its
  own copy of the Kubernetes OpenAPI schemas). All 8 manifests here pass:
  `kubeconform -summary k8s/*.yaml` → `Valid: 8, Invalid: 0, Errors: 0`.
- `kubectl apply --dry-run=client` - tried this too, and it's worth recording *why it didn't
  work* rather than silently dropping it: even "client-side" dry-run still calls out to a live
  API server first, to discover what resource types/versions exist
  (`couldn't get current server API group list: ... connection refused`) - "client-side" here
  means "don't actually create the objects," not "needs no cluster at all." That's genuinely
  cluster-dependent in a way kubeconform isn't, which is exactly why kubeconform (not kubectl) is
  the one actually used above.

Both tools are plain downloaded binaries (no installer), the same pattern used for Bicep and
Terraform elsewhere in this portfolio.

## What's here, and why each piece exists

| File | Kubernetes concept | What it does here |
|---|---|---|
| `configmap.yaml` | ConfigMap | Non-secret app configuration (`ASPNETCORE_ENVIRONMENT`, the Blob Storage container name) - the kind of value that's fine to see in `kubectl describe`, version control, or a CI log |
| `secret.yaml` | Secret | **A template, not real committed secrets** - see "A real secret never goes in this file" below |
| `api-deployment.yaml` | Deployment | Runs the API as a ReplicaSet of Pods, reads config from the ConfigMap/Secret via `envFrom`, runs as the same non-root `$APP_UID` (1654) user as the Docker image itself, with liveness/readiness probes against `/health` |
| `api-service.yaml` | Service | A stable internal DNS name (`api`) and ClusterIP that routes to whichever API Pods are currently healthy - Pods come and go (restarts, scaling, rollouts), the Service name doesn't |
| `frontend-deployment.yaml` / `frontend-service.yaml` | Deployment / Service | Same two concepts, for the nginx-served Angular frontend |
| `ingress.yaml` | Ingress | The one externally-reachable entry point - routes `/` to the frontend Service and `/api` to the API Service, the same split `frontend/nginx.conf` does for local Docker Compose, now done at the cluster's edge instead |
| `api-hpa.yaml` | HorizontalPodAutoscaler | Scales the API Deployment's replica count up/down automatically based on CPU utilization, instead of a fixed replica count that's either wasteful at low traffic or insufficient at high traffic |

Deliberately **out of scope** (see the main README's "Developer-level DevOps topics" table for the
full reasoning): Helm charts, Kustomize overlays, Operators, service mesh (Istio/Linkerd). This is
the basics list a developer-level role expects - pods, deployments, services, config/secrets,
ingress, scaling - not a platform-engineer-level setup.

## A real secret never goes in this file

`secret.yaml` as committed here has obviously-fake placeholder values
(`REPLACE_BEFORE_APPLYING`), the same "ready to connect, not pre-connected" pattern used for the
Stripe keys in the backend portfolio's `08-payments-webhooks` project. Before actually applying
it to a real cluster, replace the placeholders **in your own local copy, never commit the real
values** - or better, skip the YAML file's `stringData` entirely and create the real Secret
imperatively instead, which never writes the plaintext value to any file at all:

```bash
kubectl create secret generic report-jobs-secrets \
  --from-literal=ConnectionStrings__DefaultConnection="<the real one>" \
  --from-literal=BlobStorage__ConnectionString="<the real one>"
```

## Ingress needs an ingress controller already running in the cluster

`ingress.yaml` assumes an NGINX Ingress Controller is already installed (`ingressClassName:
nginx`) - the Ingress *resource* itself is just a routing rule; it does nothing on its own
without a controller actually watching for it. On AKS, this is usually the managed NGINX add-on
or `ingress-nginx` installed via Helm; on `kind`/`minikube`, `minikube addons enable ingress` (or
the `kind` project's own documented NGINX Ingress install) does the same thing locally.

## Try it locally first, before a real Azure account exists

```bash
# kind or minikube - both work without any cloud account at all, just a container runtime
kind create cluster
kubectl apply -f k8s/
kubectl get pods -w     # watch them come up
kubectl port-forward svc/frontend 8081:8080   # or use the Ingress once a controller is installed
```
