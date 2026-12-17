using PantryCooks.Editorial.Domain;
using PantryCooks.Editorial.Worker.Hosting;

// Editorial's publishing host (AD-01, RP.4.1): it publishes every piece whose scheduled instant has come. Scheduled
// publishing runs here and nowhere else — a schedule is a clock and publishing is a write, so a piece goes live
// because a pass found its instant had come, never because somebody happened to make a request at the right minute,
// and a desk that scheduled a season's worth never spends a visitor's request thread on it.
//
// No HTTP surface — the Api owns Editorial's routes — so it has health checks and telemetry from ServiceDefaults and
// nothing else. It consumes nothing: Identity's deletion is the Api's to answer, because that is a request-shaped
// erasure rather than long-running work, and Editorial accepts no commands on a queue of its own.

var builder = Host.CreateApplicationBuilder(args);

builder.AddServiceDefaults();
builder.AddEditorialDomain();

builder.Services.AddHostedService<ScheduledPublishSweep>();

builder.Build().Run();
