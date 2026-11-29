var builder = DistributedApplication.CreateBuilder(args);

// The v3 samples were removed during the v4 rebuild. The new samples/BlazorWebApp
// is added back here as a resource in step 10 of the rebuild plan.

builder.Build().Run();
