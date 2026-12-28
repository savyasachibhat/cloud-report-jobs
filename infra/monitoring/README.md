# Monitoring — Prometheus + Grafana (cloud portfolio Milestone 8)

**Status: config written and syntax-checked; the one piece that actually emits metrics
(`/metrics` on the API) is verified live. Prometheus/Grafana themselves have never run - no
Docker on the machine this was written on.**

This is the second of two monitoring stacks for this project, deliberately added alongside (not
instead of) Application Insights - see the main README's "Developer-level DevOps topics" table
for why both: Application Insights is the Azure-native, managed option; this one is portable and
works the same way outside Azure, which is the more broadly useful skill to actually practice.

## What's real here, and what isn't yet

| Piece | Status |
|---|---|
| `/metrics` endpoint on the API (`prometheus-net.AspNetCore`, `app.MapMetrics()` in `Program.cs`) | **Verified live** - ran the API locally (in the `Testing` environment, to sidestep an unrelated LocalDB hiccup on this machine), curled `/metrics`, confirmed real Prometheus-format output including `http_request_duration_seconds_*` (histogram) and `http_requests_in_progress` (gauge) - the exact metric names the dashboard and alert rules below are built against, not guessed from prometheus-net's docs alone |
| `prometheus.yml` (scrape config) | Written, not run - syntax-checked with `yq` |
| `alert_rules.yml` (2 alerts: error rate, p95 latency) | Written directly against the confirmed-live metric names above - the PromQL expressions themselves have never been evaluated against real traffic (no Prometheus running to evaluate them) |
| Grafana provisioning (datasource + dashboard auto-load) | Written, not run |
| `grafana/dashboards/report-jobs-api.json` (4 panels: request rate, error rate, p95 latency, in-progress requests) | Written directly against the same confirmed-live metric names - panel rendering itself unverified |

## Running it (once Docker exists - see main README)

```bash
docker compose up prometheus grafana
```

- Prometheus UI: `http://localhost:9090` - check **Status → Targets** first; `report-jobs-api`
  should show as `UP`. If it's `DOWN`, that's the very first thing to debug, before trusting
  anything else here.
- Grafana: `http://localhost:3000` (`admin` / the password in `docker-compose.yml`'s
  `GF_SECURITY_ADMIN_PASSWORD` - change it, don't reuse the committed local-dev placeholder for
  anything that isn't a throwaway local container) - the "Report Jobs API" dashboard should
  already be there via provisioning, no manual "add data source" / "import dashboard" steps
  needed.

## The two alerts, and what they'd actually need next

Prometheus can evaluate `alert_rules.yml` and mark an alert as firing, but *notifying* anyone
(Slack, email, PagerDuty) needs **Alertmanager**, a separate component not included here yet -
deliberately scoped out for now (see the main README's "Developer-level DevOps topics" - this
milestone's bar is "a couple of real alerts," not a full on-call paging pipeline). Prometheus's
own UI (`http://localhost:9090/alerts`) is enough to see an alert go from inactive → pending →
firing, which is the actual concept this milestone is demonstrating.

To genuinely test `HighErrorRate` firing (rather than just trust the PromQL is correct): the
`ReportProcessor`'s `simulateFailuresBeforeSuccess` parameter (see the main README's API table)
can deliberately produce failed reports on demand - enough of them in a 5-minute window should be
able to push the 5xx rate over 5%, assuming failed report processing actually surfaces as an HTTP
5xx somewhere in the request path (not yet confirmed either way - a genuine open question for
whoever runs this for real next, not glossed over here).
