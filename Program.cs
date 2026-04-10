using System;
using BinaryHdcService;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.ML.Tokenizers;

var builder = WebApplication.CreateBuilder(args);

// Initialize the Tiktoken (o200k_base / GPT-4o) tokenizer
var tiktoken = TiktokenTokenizer.CreateForModel("gpt-4o");

// Hybrid weighting: configurable via environment variables or appsettings
var ngramWeight = int.TryParse(builder.Configuration["Hdc:NgramWeight"], out var nw) ? nw : 1;
var subwordWeight = int.TryParse(builder.Configuration["Hdc:SubwordWeight"], out var sw) ? sw : 2;

builder.Services.AddSingleton<TokenNormalizer>(sp => new TokenNormalizer(3, tiktoken: tiktoken));
builder.Services.AddSingleton<BinaryHdcEngine>(sp => 
    new BinaryHdcEngine(sp.GetRequiredService<TokenNormalizer>(), ngramWeight, subwordWeight));

var app = builder.Build();

// --- API Endpoints ---

/// <summary>
/// Encodes a single text string into a 0x-prefixed hex string representing an 8,192-bit hypervector.
/// </summary>
app.MapPost("/encode", async (HttpContext context, BinaryHdcEngine engine) =>
{
    var request = await context.Request.ReadFromJsonAsync<EncodeRequest>();
    if (request == null || string.IsNullOrWhiteSpace(request.Text)) return Results.BadRequest("Missing 'text' field");
    
    var vector = engine.EncodeText(request.Text);
    var bytes = engine.ToByteArray(vector);
    
    // Convert to hex so Node backend can insert as 0xABCD into SQL Server
    var hexString = "0x" + Convert.ToHexString(bytes);
    
    return Results.Ok(new { hex = hexString });
});

/// <summary>
/// Binds a key and value into a single compositional hypervector.
/// </summary>
app.MapPost("/bind", async (HttpContext context, BinaryHdcEngine engine) =>
{
    var request = await context.Request.ReadFromJsonAsync<BindRequest>();
    if (request == null || request.Key == null || request.Value == null) return Results.BadRequest();

    var keyVec = engine.EncodeText(request.Key);
    var valVec = engine.EncodeText(request.Value);
    var boundVec = engine.Bind(keyVec, valVec);
    
    var bytes = engine.ToByteArray(boundVec);
    return Results.Ok(new { hex = "0x" + Convert.ToHexString(bytes) });
});

/// <summary>
/// Calculates the semantic similarity between two text strings.
/// </summary>
app.MapPost("/similarity", async (HttpContext context, BinaryHdcEngine engine) =>
{
    var request = await context.Request.ReadFromJsonAsync<SimilarityRequest>();
    if (request == null || request.TextA == null || request.TextB == null) return Results.BadRequest();
    
    var vecA = engine.EncodeText(request.TextA);
    var vecB = engine.EncodeText(request.TextB);
    var sim = engine.Similarity(vecA, vecB);
    
    return Results.Ok(new { similarity = Math.Round(sim, 4) });
});

/// <summary>
/// Encodes multiple strings in parallel.
/// </summary>
app.MapPost("/batch-encode", async (HttpContext context, BinaryHdcEngine engine) =>
{
    var request = await context.Request.ReadFromJsonAsync<BatchEncodeRequest>();
    if (request == null || request.Texts == null) return Results.BadRequest();

    // Process vectors in parallel using all CPU cores
    var results = request.Texts.AsParallel().Select(t => 
    {
        var vector = engine.EncodeText(t ?? "");
        var bytes = engine.ToByteArray(vector);
        return "0x" + Convert.ToHexString(bytes);
    }).ToList();
    
    return Results.Ok(new { hexVectors = results });
});

/// <summary>
/// Encodes a dictionary of key-value pairs (a "row") into a single holographic vector.
/// </summary>
app.MapPost("/encode-row", async (HttpContext context, BinaryHdcEngine engine) =>
{
    var request = await context.Request.ReadFromJsonAsync<Dictionary<string, string>>();
    if (request == null || request.Count == 0) return Results.BadRequest();

    var boundVectors = new List<ulong[]>();
    foreach (var kvp in request)
    {
        var keyVec = engine.EncodeText(kvp.Key);
        var valVec = engine.EncodeText(kvp.Value ?? "");
        boundVectors.Add(engine.Bind(keyVec, valVec));
    }

    var rowVector = engine.Bundle(boundVectors);
    var bytes = engine.ToByteArray(rowVector);
    
    return Results.Ok(new { hex = "0x" + Convert.ToHexString(bytes) });
});

/// <summary>
/// Encodes a list of rows in parallel.
/// </summary>
app.MapPost("/batch-encode-row", async (HttpContext context, BinaryHdcEngine engine) =>
{
    var request = await context.Request.ReadFromJsonAsync<List<Dictionary<string, string>>>();
    if (request == null || request.Count == 0) return Results.BadRequest();

    // Parallel processing across all CPU cores for bulk row operations
    var results = request.AsParallel().Select(row => 
    {
        var boundVectors = new List<ulong[]>();
        foreach (var kvp in row)
        {
            var keyVec = engine.EncodeText(kvp.Key);
            var valVec = engine.EncodeText(kvp.Value ?? "");
            boundVectors.Add(engine.Bind(keyVec, valVec));
        }
        var rowVector = engine.Bundle(boundVectors);
        var bytes = engine.ToByteArray(rowVector);
        return "0x" + Convert.ToHexString(bytes);
    }).ToList();

    return Results.Ok(new { hexVectors = results });
});

/// <summary>
/// Encodes a scalar value using Thermometer Codes.
/// </summary>
app.MapPost("/encode-scalar", async (HttpContext context, BinaryHdcEngine engine) =>
{
    var request = await context.Request.ReadFromJsonAsync<ScalarRequest>();
    if (request == null) return Results.BadRequest();
    
    var vector = engine.EncodeScalar(request.Value, request.Min, request.Max);
    var bytes = engine.ToByteArray(vector);
    return Results.Ok(new { hex = "0x" + Convert.ToHexString(bytes) });
});

/// <summary>
/// Encodes an ordered sequence of events into a single vector using permutations.
/// </summary>
app.MapPost("/encode-sequence", async (HttpContext context, BinaryHdcEngine engine) =>
{
    var request = await context.Request.ReadFromJsonAsync<SequenceRequest>();
    if (request == null || request.Events == null || request.Events.Count == 0) return Results.BadRequest();

    var permutedVectors = new List<ulong[]>();
    for (int i = 0; i < request.Events.Count; i++)
    {
        var vec = engine.EncodeText(request.Events[i]);
        // Shift each event vector by its position in the timeline
        permutedVectors.Add(engine.Permute(vec, i + 1));
    }
    
    var seqVector = engine.Bundle(permutedVectors);
    var bytes = engine.ToByteArray(seqVector);
    return Results.Ok(new { hex = "0x" + Convert.ToHexString(bytes) });
});

/// <summary>
/// Extracts a value from a bound context (holographic extraction).
/// </summary>
app.MapPost("/unbind-query", async (HttpContext context, BinaryHdcEngine engine) =>
{
    var request = await context.Request.ReadFromJsonAsync<UnbindRequest>();
    if (request == null || request.BoundHex == null || request.Key == null) return Results.BadRequest();

    var boundBytes = Convert.FromHexString(request.BoundHex.Replace("0x", ""));
    var boundVec = engine.FromByteArray(boundBytes);
    var keyVec = engine.EncodeText(request.Key);
    
    // Unbind the vector
    var extractedValVec = engine.Unbind(boundVec, keyVec);
    
    // Test similarity of extracted concept against expected value if provided
    double similarity = 0;
    if (!string.IsNullOrEmpty(request.ExpectedValue))
    {
        var expectedVec = engine.EncodeText(request.ExpectedValue);
        similarity = engine.Similarity(extractedValVec, expectedVec);
    }
    
    return Results.Ok(new { 
        extractedHex = "0x" + Convert.ToHexString(engine.ToByteArray(extractedValVec)),
        similarityToExpected = Math.Round(similarity, 4)
    });
});

/// <summary>
/// Encodes a row with specific importance weights for each field.
/// </summary>
app.MapPost("/encode-row-weighted", async (HttpContext context, BinaryHdcEngine engine) =>
{
    var request = await context.Request.ReadFromJsonAsync<Dictionary<string, WeightedValue>>();
    if (request == null || request.Count == 0) return Results.BadRequest();

    var boundVectors = new List<ulong[]>();
    var weights = new List<int>();
    
    foreach (var kvp in request)
    {
        var keyVec = engine.EncodeText(kvp.Key);
        var valVec = engine.EncodeText(kvp.Value.Value ?? "");
        boundVectors.Add(engine.Bind(keyVec, valVec));
        weights.Add(kvp.Value.Weight > 0 ? kvp.Value.Weight : 1);
    }

    var rowVector = engine.Bundle(boundVectors, weights);
    var bytes = engine.ToByteArray(rowVector);
    
    return Results.Ok(new { hex = "0x" + Convert.ToHexString(bytes) });
});

/// <summary>
/// Performs a bulk similarity search (top-K) against a list of target vectors.
/// </summary>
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

    return Results.Ok(results);
});

app.Run();

/// <summary>Request for encoding a single text string.</summary>
public class EncodeRequest { public string? Text { get; set; } }

/// <summary>Request for binding a key and a value.</summary>
public class BindRequest { public string? Key { get; set; } public string? Value { get; set; } }

/// <summary>Request for calculating similarity between two text strings.</summary>
public class SimilarityRequest { public string? TextA { get; set; } public string? TextB { get; set; } }

/// <summary>Request for encoding multiple text strings in batch.</summary>
public class BatchEncodeRequest { public List<string>? Texts { get; set; } }

/// <summary>Request for encoding a scalar value within a range.</summary>
public class ScalarRequest { public double Value { get; set; } public double Min { get; set; } public double Max { get; set; } }

/// <summary>Request for encoding an ordered sequence of event tokens.</summary>
public class SequenceRequest { public List<string>? Events { get; set; } }

/// <summary>Request for extracting a value from a bound hypervector.</summary>
public class UnbindRequest { public string? BoundHex { get; set; } public string? Key { get; set; } public string? ExpectedValue { get; set; } }

/// <summary>A value associated with a weight for bundling.</summary>
public class WeightedValue { public string? Value { get; set; } public int Weight { get; set; } }

/// <summary>Request for performing a bulk similarity search.</summary>
public class BatchSimilarityRequest { public string? QueryHex { get; set; } public List<TargetVector>? Targets { get; set; } }

/// <summary>A target vector for similarity comparison.</summary>
public class TargetVector { public string? Id { get; set; } public string? Hex { get; set; } }
