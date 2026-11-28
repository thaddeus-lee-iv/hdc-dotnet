using System;
using BinaryHdcService;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.ML.Tokenizers;
using Microsoft.OpenApi.Models;

var builder = WebApplication.CreateBuilder(args);
var tiktoken = TiktokenTokenizer.CreateForModel("gpt-4o");

// Hybrid weighting: configurable via environment variables or appsettings
var ngramWeight = int.TryParse(builder.Configuration["Hdc:NgramWeight"], out var nw) ? nw : 1;
var subwordWeight = int.TryParse(builder.Configuration["Hdc:SubwordWeight"], out var sw) ? sw : 2;

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "HDC Semantic Engine",
        Version = "v1",
        Description = "Binary hyperdimensional computing endpoints for deterministic text, row, scalar, sequence, and context-packet encoding. All vector results are returned as SQL Server-compatible 0x-prefixed VARBINARY(1024) hex strings."
    });
    var xmlFile = $"{System.Reflection.Assembly.GetExecutingAssembly().GetName().Name}.xml";
    var xmlPath = Path.Combine(AppContext.BaseDirectory, xmlFile);
    if (File.Exists(xmlPath))
    {
        options.IncludeXmlComments(xmlPath);
    }
});
builder.Services.AddSingleton<TokenNormalizer>(sp => new TokenNormalizer(3, tiktoken: tiktoken));
builder.Services.AddSingleton<BinaryHdcEngine>(sp => new BinaryHdcEngine(sp.GetRequiredService<TokenNormalizer>(), ngramWeight, subwordWeight));

var app = builder.Build();

app.UseSwagger();
app.UseSwaggerUI(options =>
{
    options.SwaggerEndpoint("v1/swagger.json", "Binary HDC Service API v1");
    options.RoutePrefix = "swagger";
});

var startedAtUtc = DateTime.UtcNow;
long requestCount = 0;
app.Use(async (ctx, nxt) =>
{
    if (ctx.Request.Path.StartsWithSegments("/encode") ||
        ctx.Request.Path.StartsWithSegments("/batch-encode") ||
        ctx.Request.Path.StartsWithSegments("/encode-row") ||
        ctx.Request.Path.StartsWithSegments("/batch-encode-row") ||
        ctx.Request.Path.StartsWithSegments("/encode-scalar") ||
        ctx.Request.Path.StartsWithSegments("/encode-sequence") ||
        ctx.Request.Path.StartsWithSegments("/encode-context-packet") ||
        ctx.Request.Path.StartsWithSegments("/batch-similarity") ||
        ctx.Request.Path.StartsWithSegments("/similarity") ||
        ctx.Request.Path.StartsWithSegments("/bind") ||
        ctx.Request.Path.StartsWithSegments("/unbind-query") ||
        ctx.Request.Path.StartsWithSegments("/encode-row-weighted") ||
        ctx.Request.Path.StartsWithSegments("/batch-encode-row-weighted"))
    {
        System.Threading.Interlocked.Increment(ref requestCount);
    }
    await nxt();
});

app.MapGet("/health", () => Results.Json(new {
    status = "ok",
    service = "BinaryHdcService",
    framework = ".NET " + Environment.Version.ToString(),
    uptimeSec = (int)(DateTime.UtcNow - startedAtUtc).TotalSeconds
})).WithName("Health").WithTags("Diagnostics");

app.MapGet("/metrics", () =>
{
    var proc = System.Diagnostics.Process.GetCurrentProcess();
    proc.Refresh();
    var gc = GC.GetGCMemoryInfo();
    return Results.Json(new {
        service = "BinaryHdcService",
        framework = ".NET " + Environment.Version.ToString(),
        pid = proc.Id,
        startedAtUtc = startedAtUtc.ToString("o"),
        uptimeSec = (int)(DateTime.UtcNow - startedAtUtc).TotalSeconds,
        cpu = new {
            totalProcessorMs = (long)proc.TotalProcessorTime.TotalMilliseconds,
            userProcessorMs = (long)proc.UserProcessorTime.TotalMilliseconds,
            cores = Environment.ProcessorCount
        },
        memory = new {
            workingSetMB = Math.Round(proc.WorkingSet64 / 1048576.0, 1),
            privateMB = Math.Round(proc.PrivateMemorySize64 / 1048576.0, 1),
            managedHeapMB = Math.Round(GC.GetTotalMemory(false) / 1048576.0, 1),
            heapCommittedMB = Math.Round(gc.HeapSizeBytes / 1048576.0, 1)
        },
        threads = proc.Threads.Count,
        gc = new {
            gen0 = GC.CollectionCount(0),
            gen1 = GC.CollectionCount(1),
            gen2 = GC.CollectionCount(2)
        },
        encode = new {
            totalRequests = System.Threading.Interlocked.Read(ref requestCount),
            ngramWeight,
            subwordWeight,
            vectorBits = 8192
        }
    });
}).WithName("Metrics").WithTags("Diagnostics")
  .WithDescription("Live process-level resource snapshot (CPU, memory, GC, threads) for the HDC microservice.");

app.MapPost("/encode", async (HttpContext context, BinaryHdcEngine engine) =>
{
    var request = await context.Request.ReadFromJsonAsync<EncodeRequest>();
    if (request == null || string.IsNullOrWhiteSpace(request.Text)) return Results.BadRequest("Missing 'text' field");

    var vector = engine.EncodeText(request.Text);
    var bytes = engine.ToByteArray(vector);

    // Convert to hex so upstream callers can insert as 0xABCD into SQL Server
    var hexString = "0x" + Convert.ToHexString(bytes);

    return Results.Ok(new HexResponse { Hex = hexString });
})
.WithTags("Core Encoding")
.WithSummary("Encode raw text into an HDC vector")
.WithDescription("Normalizes text, generates word-scoped tri-grams and BPE subwords, hashes each token deterministically, and pools them into one 8,192-bit semantic fingerprint.")
.Accepts<EncodeRequest>("application/json")
.Produces<HexResponse>(StatusCodes.Status200OK)
.Produces(StatusCodes.Status400BadRequest)
.WithOpenApi(operation =>
{
    operation.RequestBody!.Content["application/json"].Example = OpenApiExamples.EncodeRequestExample();
    operation.Responses["200"].Content["application/json"].Example = OpenApiExamples.HexResponseExample();
    return operation;
});

app.MapPost("/bind", async (HttpContext context, BinaryHdcEngine engine) =>
{
    var request = await context.Request.ReadFromJsonAsync<BindRequest>();
    if (request == null || request.Key == null || request.Value == null) return Results.BadRequest();

    var keyVec = engine.EncodeText(request.Key);
    var valVec = engine.EncodeText(request.Value);
    var boundVec = engine.Bind(keyVec, valVec);

    var bytes = engine.ToByteArray(boundVec);
    return Results.Ok(new HexResponse { Hex = "0x" + Convert.ToHexString(bytes) });
})
.WithTags("Core Encoding")
.WithSummary("Bind a key and value vector with XOR")
.WithDescription("Encodes the provided key and value independently, then XOR-binds them into a new vector that represents the linked concept.")
.Accepts<BindRequest>("application/json")
.Produces<HexResponse>(StatusCodes.Status200OK)
.Produces(StatusCodes.Status400BadRequest)
.WithOpenApi(operation =>
{
    operation.RequestBody!.Content["application/json"].Example = OpenApiExamples.BindRequestExample();
    operation.Responses["200"].Content["application/json"].Example = OpenApiExamples.HexResponseExample();
    return operation;
});

app.MapPost("/similarity", async (HttpContext context, BinaryHdcEngine engine) =>
{
    var request = await context.Request.ReadFromJsonAsync<SimilarityRequest>();
    if (request == null || request.TextA == null || request.TextB == null) return Results.BadRequest();

    var vecA = engine.EncodeText(request.TextA);
    var vecB = engine.EncodeText(request.TextB);
    var sim = engine.Similarity(vecA, vecB);

    return Results.Ok(new SimilarityResponse { Similarity = Math.Round(sim, 4) });
})
.WithTags("Core Encoding")
.WithSummary("Measure similarity between two text payloads")
.WithDescription("Encodes both text inputs and computes normalized Hamming similarity across the full 8,192-bit vector space.")
.Accepts<SimilarityRequest>("application/json")
.Produces<SimilarityResponse>(StatusCodes.Status200OK)
.Produces(StatusCodes.Status400BadRequest)
.WithOpenApi(operation =>
{
    operation.RequestBody!.Content["application/json"].Example = OpenApiExamples.SimilarityRequestExample();
    operation.Responses["200"].Content["application/json"].Example = OpenApiExamples.SimilarityResponseExample();
    return operation;
});

app.MapPost("/batch-encode", async (HttpContext context, BinaryHdcEngine engine) =>
{
    var request = await context.Request.ReadFromJsonAsync<BatchEncodeRequest>();
    if (request == null || request.Texts == null) return Results.BadRequest();

    var results = request.Texts.AsParallel().AsOrdered().Select(t =>
    {
        var vector = engine.EncodeText(t ?? "");
        var bytes = engine.ToByteArray(vector);
        return "0x" + Convert.ToHexString(bytes);
    }).ToList();

    return Results.Ok(new BatchHexResponse { HexVectors = results });
})
.WithTags("Core Encoding")
.WithSummary("Batch-encode many text payloads")
.WithDescription("Runs the /encode pipeline across a list of strings in parallel while preserving input order.")
.Accepts<BatchEncodeRequest>("application/json")
.Produces<BatchHexResponse>(StatusCodes.Status200OK)
.Produces(StatusCodes.Status400BadRequest)
.WithOpenApi(operation =>
{
    operation.RequestBody!.Content["application/json"].Example = OpenApiExamples.BatchEncodeRequestExample();
    operation.Responses["200"].Content["application/json"].Example = OpenApiExamples.BatchHexResponseExample();
    return operation;
});

app.MapPost("/encode-row", async (HttpContext context, BinaryHdcEngine engine) =>
{
    var request = await context.Request.ReadFromJsonAsync<Dictionary<string, string>>();
    if (request == null || request.Count == 0) return Results.BadRequest();

    var boundVectors = new List<ulong[]>();
    foreach (var kvp in request)
    {
        if (string.IsNullOrWhiteSpace(kvp.Value)) continue;
        var keyVec = engine.EncodeText(kvp.Key);
        var valVec = engine.EncodeText(kvp.Value);
        boundVectors.Add(engine.Bind(keyVec, valVec));
    }

    var rowVector = engine.Bundle(boundVectors);
    var bytes = engine.ToByteArray(rowVector);

    return Results.Ok(new HexResponse { Hex = "0x" + Convert.ToHexString(bytes) });
})
.WithTags("Row Encoding")
.WithSummary("Encode a flat key-value record")
.WithDescription("Binds every non-blank key-value pair with XOR and majority-bundles the bound vectors into a single row-level representation.")
.Accepts<Dictionary<string, string>>("application/json")
.Produces<HexResponse>(StatusCodes.Status200OK)
.Produces(StatusCodes.Status400BadRequest)
.WithOpenApi(operation =>
{
    operation.RequestBody!.Content["application/json"].Example = OpenApiExamples.RowEncodeRequestExample();
    operation.Responses["200"].Content["application/json"].Example = OpenApiExamples.HexResponseExample();
    return operation;
});

app.MapPost("/batch-encode-row", async (HttpContext context, BinaryHdcEngine engine) =>
{
    var request = await context.Request.ReadFromJsonAsync<List<Dictionary<string, string>>>();
    if (request == null || request.Count == 0) return Results.BadRequest();

    var results = request.AsParallel().AsOrdered().Select(row =>
    {
        var boundVectors = new List<ulong[]>();
        foreach (var kvp in row)
        {
            if (string.IsNullOrWhiteSpace(kvp.Value)) continue;
            var keyVec = engine.EncodeText(kvp.Key);
            var valVec = engine.EncodeText(kvp.Value);
            boundVectors.Add(engine.Bind(keyVec, valVec));
        }
        var rowVector = engine.Bundle(boundVectors);
        var bytes = engine.ToByteArray(rowVector);
        return "0x" + Convert.ToHexString(bytes);
    }).ToList();

    return Results.Ok(new BatchHexResponse { HexVectors = results });
})
.WithTags("Row Encoding")
.WithSummary("Batch-encode many flat records")
.WithDescription("Encodes an array of dictionaries in parallel using the /encode-row pipeline while preserving input order.")
.Accepts<List<Dictionary<string, string>>>("application/json")
.Produces<BatchHexResponse>(StatusCodes.Status200OK)
.Produces(StatusCodes.Status400BadRequest)
.WithOpenApi(operation =>
{
    operation.RequestBody!.Content["application/json"].Example = OpenApiExamples.BatchRowEncodeRequestExample();
    operation.Responses["200"].Content["application/json"].Example = OpenApiExamples.BatchHexResponseExample();
    return operation;
});

app.MapPost("/encode-scalar", async (HttpContext context, BinaryHdcEngine engine) =>
{
    var request = await context.Request.ReadFromJsonAsync<ScalarRequest>();
    if (request == null) return Results.BadRequest();

    var vector = engine.EncodeScalar(request.Value, request.Min, request.Max);
    var bytes = engine.ToByteArray(vector);
    return Results.Ok(new HexResponse { Hex = "0x" + Convert.ToHexString(bytes) });
})
.WithTags("Advanced Holographics")
.WithSummary("Encode a scalar with thermometer coding")
.WithDescription("Interpolates the numeric value between deterministic min and max anchor vectors so nearby values produce similar vectors while preserving range ordering.")
.Accepts<ScalarRequest>("application/json")
.Produces<HexResponse>(StatusCodes.Status200OK)
.Produces(StatusCodes.Status400BadRequest)
.WithOpenApi(operation =>
{
    operation.RequestBody!.Content["application/json"].Example = OpenApiExamples.ScalarRequestExample();
    operation.Responses["200"].Content["application/json"].Example = OpenApiExamples.HexResponseExample();
    return operation;
});

app.MapPost("/encode-sequence", async (HttpContext context, BinaryHdcEngine engine) =>
{
    var request = await context.Request.ReadFromJsonAsync<SequenceRequest>();
    if (request == null || request.Events == null || request.Events.Count == 0) return Results.BadRequest();

    var permutedVectors = new List<ulong[]>();
    for (int i = 0; i < request.Events.Count; i++)
    {
        var vec = engine.EncodeText(request.Events[i]);
        permutedVectors.Add(engine.Permute(vec, i + 1));
    }

    var seqVector = engine.Bundle(permutedVectors);
    var bytes = engine.ToByteArray(seqVector);
    return Results.Ok(new HexResponse { Hex = "0x" + Convert.ToHexString(bytes) });
})
.WithTags("Advanced Holographics")
.WithSummary("Encode ordered events into one vector")
.WithDescription("Encodes each event token, cyclically permutes it by position, and bundles the permuted vectors so A->B produces a different result than B->A.")
.Accepts<SequenceRequest>("application/json")
.Produces<HexResponse>(StatusCodes.Status200OK)
.Produces(StatusCodes.Status400BadRequest)
.WithOpenApi(operation =>
{
    operation.RequestBody!.Content["application/json"].Example = OpenApiExamples.SequenceRequestExample();
    operation.Responses["200"].Content["application/json"].Example = OpenApiExamples.HexResponseExample();
    return operation;
});

app.MapPost("/encode-context-packet", async (HttpContext context, BinaryHdcEngine engine) =>
{
    var request = await context.Request.ReadFromJsonAsync<ContextPacketRequest>();
    if (request == null || ((request.Fields == null || request.Fields.Count == 0) && (request.SequencePath == null || request.SequencePath.Count == 0)))
    {
        return Results.BadRequest("Context packet requires weighted fields and/or a sequence path.");
    }

    var packetVectors = new List<ulong[]>();
    var packetWeights = new List<int>();

    if (request.Fields != null)
    {
        foreach (var kvp in request.Fields)
        {
            if (kvp.Value == null || string.IsNullOrWhiteSpace(kvp.Value.Value)) continue;
            var keyVec = engine.EncodeText(kvp.Key);
            var valVec = engine.EncodeText(kvp.Value.Value);
            packetVectors.Add(engine.Bind(keyVec, valVec));
            packetWeights.Add(kvp.Value.Weight > 0 ? kvp.Value.Weight : 1);
        }
    }

    if (request.SequencePath != null && request.SequencePath.Count > 0)
    {
        var seqVectors = new List<ulong[]>();
        for (int i = 0; i < request.SequencePath.Count; i++)
        {
            if (string.IsNullOrWhiteSpace(request.SequencePath[i])) continue;
            var vec = engine.EncodeText(request.SequencePath[i]);
            seqVectors.Add(engine.Permute(vec, i + 1));
        }

        if (seqVectors.Count > 0)
        {
            var seqVector = engine.Bundle(seqVectors);
            var pathKeyVec = engine.EncodeText("HierarchyPath");
            packetVectors.Add(engine.Bind(pathKeyVec, seqVector));
            packetWeights.Add(request.SequenceWeight > 0 ? request.SequenceWeight : 1);
        }
    }

    var packetVector = engine.Bundle(packetVectors, packetWeights);
    return Results.Ok(new HexResponse { Hex = "0x" + Convert.ToHexString(engine.ToByteArray(packetVector)) });
})
.WithTags("Advanced Holographics")
.WithSummary("Encode a hybrid weighted context packet")
.WithDescription("Combines weighted field bindings with an optional ordered sequence path bound to HierarchyPath into one context vector.")
.Accepts<ContextPacketRequest>("application/json")
.Produces<HexResponse>(StatusCodes.Status200OK)
.Produces(StatusCodes.Status400BadRequest)
.WithOpenApi(operation =>
{
    operation.RequestBody!.Content["application/json"].Example = OpenApiExamples.ContextPacketRequestExample();
    operation.Responses["200"].Content["application/json"].Example = OpenApiExamples.HexResponseExample();
    return operation;
});

app.MapPost("/unbind-query", async (HttpContext context, BinaryHdcEngine engine) =>
{
    var request = await context.Request.ReadFromJsonAsync<UnbindRequest>();
    if (request == null || request.BoundHex == null || request.Key == null) return Results.BadRequest();

    var boundBytes = Convert.FromHexString(request.BoundHex.Replace("0x", ""));
    var boundVec = engine.FromByteArray(boundBytes);
    var keyVec = engine.EncodeText(request.Key);

    var extractedValVec = engine.Unbind(boundVec, keyVec);

    double similarity = 0;
    if (!string.IsNullOrEmpty(request.ExpectedValue))
    {
        var expectedVec = engine.EncodeText(request.ExpectedValue);
        similarity = engine.Similarity(extractedValVec, expectedVec);
    }

    return Results.Ok(new UnbindResponse {
        ExtractedHex = "0x" + Convert.ToHexString(engine.ToByteArray(extractedValVec)),
        SimilarityToExpected = Math.Round(similarity, 4)
    });
})
.WithTags("Advanced Holographics")
.WithSummary("Unbind a concept from a bundled vector")
.WithDescription("XOR-unbinds a bundled hex vector with the supplied key and optionally compares the recovered signal to an expected value.")
.Accepts<UnbindRequest>("application/json")
.Produces<UnbindResponse>(StatusCodes.Status200OK)
.Produces(StatusCodes.Status400BadRequest)
.WithOpenApi(operation =>
{
    operation.RequestBody!.Content["application/json"].Example = OpenApiExamples.UnbindRequestExample();
    operation.Responses["200"].Content["application/json"].Example = OpenApiExamples.UnbindResponseExample();
    return operation;
});

app.MapPost("/encode-row-weighted", async (HttpContext context, BinaryHdcEngine engine) =>
{
    var request = await context.Request.ReadFromJsonAsync<Dictionary<string, WeightedValue>>();
    if (request == null || request.Count == 0) return Results.BadRequest();

    var boundVectors = new List<ulong[]>();
    var weights = new List<int>();

    foreach (var kvp in request)
    {
        if (kvp.Value == null || string.IsNullOrWhiteSpace(kvp.Value.Value)) continue;
        var keyVec = engine.EncodeText(kvp.Key);
        var valVec = engine.EncodeText(kvp.Value.Value);
        boundVectors.Add(engine.Bind(keyVec, valVec));
        weights.Add(kvp.Value.Weight > 0 ? kvp.Value.Weight : 1);
    }

    var rowVector = engine.Bundle(boundVectors, weights);
    var bytes = engine.ToByteArray(rowVector);

    return Results.Ok(new HexResponse { Hex = "0x" + Convert.ToHexString(bytes) });
})
.WithTags("Advanced Holographics")
.WithSummary("Encode a weighted flat record")
.WithDescription("Same as /encode-row, with an integer weight per non-blank field to adjust its vote in majority bundling.")
.Accepts<Dictionary<string, WeightedValue>>("application/json")
.Produces<HexResponse>(StatusCodes.Status200OK)
.Produces(StatusCodes.Status400BadRequest)
.WithOpenApi(operation =>
{
    operation.RequestBody!.Content["application/json"].Example = OpenApiExamples.WeightedRowRequestExample();
    operation.Responses["200"].Content["application/json"].Example = OpenApiExamples.HexResponseExample();
    return operation;
});

app.MapPost("/batch-encode-row-weighted", async (HttpContext context, BinaryHdcEngine engine) =>
{
    var request = await context.Request.ReadFromJsonAsync<List<Dictionary<string, WeightedValue>>>();
    if (request == null || request.Count == 0) return Results.BadRequest();

    var results = request.AsParallel().AsOrdered().Select(row =>
    {
        var boundVectors = new List<ulong[]>();
        var weights = new List<int>();
        foreach (var kvp in row)
        {
            if (kvp.Value == null || string.IsNullOrWhiteSpace(kvp.Value.Value)) continue;
            var keyVec = engine.EncodeText(kvp.Key);
            var valVec = engine.EncodeText(kvp.Value.Value);
            boundVectors.Add(engine.Bind(keyVec, valVec));
            weights.Add(kvp.Value.Weight > 0 ? kvp.Value.Weight : 1);
        }
        var rowVector = engine.Bundle(boundVectors, weights);
        var bytes = engine.ToByteArray(rowVector);
        return "0x" + Convert.ToHexString(bytes);
    }).ToList();

    return Results.Ok(new BatchHexResponse { HexVectors = results });
})
.WithTags("Advanced Holographics")
.WithSummary("Batch-encode many weighted flat records")
.WithDescription("Parallelized version of /encode-row-weighted that preserves input ordering.")
.Accepts<List<Dictionary<string, WeightedValue>>>("application/json")
.Produces<BatchHexResponse>(StatusCodes.Status200OK)
.Produces(StatusCodes.Status400BadRequest);

app.MapPost("/batch-similarity", async (HttpContext context, BinaryHdcEngine engine) =>
{
    var request = await context.Request.ReadFromJsonAsync<BatchSimilarityRequest>();
    if (request == null || string.IsNullOrEmpty(request.QueryHex) || request.Targets == null) return Results.BadRequest();

    var queryBytes = Convert.FromHexString(request.QueryHex.Replace("0x", ""));
    var queryVec = engine.FromByteArray(queryBytes);

    var results = request.Targets.AsParallel().Select(t =>
    {
        var targetBytes = Convert.FromHexString(t.Hex?.Replace("0x", "") ?? "");
        var targetVec = engine.FromByteArray(targetBytes);
        var sim = engine.Similarity(queryVec, targetVec);
        return new { Id = t.Id, Similarity = Math.Round(sim, 4) };
    }).OrderByDescending(r => r.Similarity).ToList();

    return Results.Ok(results.Select(r => new BatchSimilarityResult { Id = r.Id, Similarity = r.Similarity }));
})
.WithTags("Similarity")
.WithSummary("Score one query vector against many targets")
.WithDescription("Computes normalized Hamming similarity for each target vector in parallel and returns ranked results in descending similarity order.")
.Accepts<BatchSimilarityRequest>("application/json")
.Produces<IEnumerable<BatchSimilarityResult>>(StatusCodes.Status200OK)
.Produces(StatusCodes.Status400BadRequest)
.WithOpenApi(operation =>
{
    operation.RequestBody!.Content["application/json"].Example = OpenApiExamples.BatchSimilarityRequestExample();
    operation.Responses["200"].Content["application/json"].Example = OpenApiExamples.BatchSimilarityResponseExample();
    return operation;
});

app.Run();
