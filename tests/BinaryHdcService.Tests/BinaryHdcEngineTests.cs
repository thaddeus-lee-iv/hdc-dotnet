using BinaryHdcService;
using Microsoft.ML.Tokenizers;
using Xunit;

namespace BinaryHdcService.Tests;

public class BinaryHdcEngineTests
{
    private static readonly Tokenizer SharedTiktoken = TiktokenTokenizer.CreateForModel("gpt-4o");

    private static BinaryHdcEngine CreateHybridEngine(int ngramWeight = 1, int subwordWeight = 2)
    {
        var normalizer = new TokenNormalizer(3, tiktoken: SharedTiktoken);
        return new BinaryHdcEngine(normalizer, ngramWeight, subwordWeight);
    }

    [Fact]
    public void EncodeText_IsDeterministicAcrossInstances()
    {
        var engineA = CreateHybridEngine();
        var engineB = CreateHybridEngine();

        var vecA = engineA.EncodeText("Medical Emergency");
        var vecB = engineB.EncodeText("Medical Emergency");

        Assert.Equal(BinaryHdcEngine.UlongCount, vecA.Length);
        Assert.Equal(1.0, engineA.Similarity(vecA, vecB), 6);
    }

    [Fact]
    public void BindAndUnbind_RecoversOriginalValueVector()
    {
        var engine = CreateHybridEngine();
        var key = engine.EncodeText("Status");
        var value = engine.EncodeText("Active");

        var bound = engine.Bind(key, value);
        var unbound = engine.Unbind(bound, key);

        Assert.InRange(engine.Similarity(bound, key), 0.45, 0.55);
        Assert.InRange(engine.Similarity(bound, value), 0.45, 0.55);
        Assert.Equal(1.0, engine.Similarity(unbound, value), 6);
    }

    [Fact]
    public void HybridTokenizer_CapturesMorphologyNormalizationAndDigits()
    {
        var engine = CreateHybridEngine(ngramWeight: 1, subwordWeight: 2);

        var dispatch = engine.EncodeText("Dispatch");
        var dispatched = engine.EncodeText("Dispatched");
        Assert.True(engine.Similarity(dispatch, dispatched) > 0.65);

        var camel = engine.EncodeText("MedicalEmergency");
        var spaced = engine.EncodeText("medical emergency");
        Assert.Equal(1.0, engine.Similarity(camel, spaced), 6);

        var b1 = engine.EncodeText("B1");
        var b2 = engine.EncodeText("B2");
        Assert.True(engine.Similarity(b1, b2) < 1.0);

        var order1 = engine.EncodeText("Order 12345");
        var order2 = engine.EncodeText("Order 98765");
        Assert.Equal(1.0, engine.Similarity(order1, order2), 6);

        var unrelated = engine.EncodeText("Quantum Toaster");
        Assert.InRange(engine.Similarity(spaced, unrelated), 0.40, 0.60);
    }

    [Fact]
    public void Bundle_RespectsWeightsAndResolvesEvenTiesDeterministically()
    {
        var engineA = CreateHybridEngine();
        var engineB = CreateHybridEngine();

        var boundHigh = engineA.Bind(engineA.EncodeText("Type"), engineA.EncodeText("Medical"));
        var boundLow = engineA.Bind(engineA.EncodeText("Notes"), engineA.EncodeText("Routine"));

        var weighted = engineA.Bundle(new[] { boundHigh, boundLow }, new[] { 10, 1 });
        Assert.Equal(1.0, engineA.Similarity(weighted, boundHigh), 6);

        var tie1 = engineA.Bundle(new[] { boundHigh, boundLow }, new[] { 1, 1 });
        var tie2 = engineB.Bundle(new[] { boundHigh, boundLow }, new[] { 1, 1 });
        Assert.Equal(1.0, engineA.Similarity(tie1, tie2), 6);
    }

    [Fact]
    public void EncodeScalar_IsMonotonicAndClampedToBounds()
    {
        var engine = CreateHybridEngine();

        var sNeg = engine.EncodeScalar(-10.0, 0.0, 100.0);
        var s0 = engine.EncodeScalar(0.0, 0.0, 100.0);
        var s45 = engine.EncodeScalar(45.0, 0.0, 100.0);
        var s50 = engine.EncodeScalar(50.0, 0.0, 100.0);
        var s95 = engine.EncodeScalar(95.0, 0.0, 100.0);
        var s100 = engine.EncodeScalar(100.0, 0.0, 100.0);
        var sOver = engine.EncodeScalar(150.0, 0.0, 100.0);

        Assert.Equal(1.0, engine.Similarity(sNeg, s0), 6);
        Assert.Equal(1.0, engine.Similarity(sOver, s100), 6);
        Assert.True(engine.Similarity(s45, s50) > engine.Similarity(s45, s95));
    }

    [Fact]
    public void Permute_DistinguishesSequenceOrder()
    {
        var engine = CreateHybridEngine();

        var eventsForward = new[] { "Pending", "Dispatched", "OnScene" };
        var eventsReversed = new[] { "OnScene", "Dispatched", "Pending" };

        var fwd = engine.Bundle(eventsForward.Select((e, i) => engine.Permute(engine.EncodeText(e), i + 1)).ToList());
        var rev = engine.Bundle(eventsReversed.Select((e, i) => engine.Permute(engine.EncodeText(e), i + 1)).ToList());

        Assert.True(engine.Similarity(fwd, rev) < 0.75);
    }

    [Fact]
    public void ByteArraySerialization_RoundTrips1024BytesLosslessly()
    {
        var engine = CreateHybridEngine();
        var original = engine.EncodeText("Serialization Check");

        var bytes = engine.ToByteArray(original);
        var restored = engine.FromByteArray(bytes);

        Assert.Equal(1024, bytes.Length);
        Assert.Equal(1.0, engine.Similarity(original, restored), 6);
    }
}
