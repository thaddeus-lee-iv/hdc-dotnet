using Microsoft.OpenApi.Any;

public class EncodeRequest { public string? Text { get; set; } }
public class BindRequest { public string? Key { get; set; } public string? Value { get; set; } }
public class SimilarityRequest { public string? TextA { get; set; } public string? TextB { get; set; } }
public class BatchEncodeRequest { public List<string>? Texts { get; set; } }
public class ScalarRequest { public double Value { get; set; } public double Min { get; set; } public double Max { get; set; } }
public class SequenceRequest { public List<string>? Events { get; set; } }
public class UnbindRequest { public string? BoundHex { get; set; } public string? Key { get; set; } public string? ExpectedValue { get; set; } }
public class WeightedValue { public string? Value { get; set; } public int Weight { get; set; } }
public class ContextPacketRequest { public Dictionary<string, WeightedValue>? Fields { get; set; } public List<string>? SequencePath { get; set; } public int SequenceWeight { get; set; } }
public class BatchSimilarityRequest { public string? QueryHex { get; set; } public List<TargetVector>? Targets { get; set; } }
public class TargetVector { public string? Id { get; set; } public string? Hex { get; set; } }
public class HexResponse { public string Hex { get; set; } = string.Empty; }
public class BatchHexResponse { public IEnumerable<string> HexVectors { get; set; } = Array.Empty<string>(); }
public class SimilarityResponse { public double Similarity { get; set; } }
public class UnbindResponse { public string ExtractedHex { get; set; } = string.Empty; public double SimilarityToExpected { get; set; } }
public class BatchSimilarityResult { public string? Id { get; set; } public double Similarity { get; set; } }

public static class OpenApiExamples
{
    public static OpenApiObject EncodeRequestExample() => new()
    {
        ["text"] = new OpenApiString("Ambulance Dispatched to North Campus")
    };

    public static OpenApiObject BindRequestExample() => new()
    {
        ["key"] = new OpenApiString("Status"),
        ["value"] = new OpenApiString("Active")
    };

    public static OpenApiObject SimilarityRequestExample() => new()
    {
        ["textA"] = new OpenApiString("Critical network outage response"),
        ["textB"] = new OpenApiString("Emergency infrastructure incident")
    };

    public static OpenApiObject BatchEncodeRequestExample() => new()
    {
        ["texts"] = new OpenApiArray
        {
            new OpenApiString("Fire alarm acknowledged"),
            new OpenApiString("Medical standby crew"),
            new OpenApiString("Executive protection briefing")
        }
    };

    public static OpenApiObject RowEncodeRequestExample() => new()
    {
        ["department"] = new OpenApiString("Infrastructure"),
        ["priority"] = new OpenApiString("Critical"),
        ["callType"] = new OpenApiString("Emergency"),
        ["location"] = new OpenApiString("Dallas Operations Center")
    };

    public static OpenApiArray BatchRowEncodeRequestExample() => new()
    {
        new OpenApiObject
        {
            ["department"] = new OpenApiString("Security"),
            ["priority"] = new OpenApiString("High")
        },
        new OpenApiObject
        {
            ["department"] = new OpenApiString("Medical"),
            ["priority"] = new OpenApiString("Medium")
        }
    };

    public static OpenApiObject ScalarRequestExample() => new()
    {
        ["value"] = new OpenApiDouble(45),
        ["min"] = new OpenApiDouble(0),
        ["max"] = new OpenApiDouble(100)
    };

    public static OpenApiObject SequenceRequestExample() => new()
    {
        ["events"] = new OpenApiArray
        {
            new OpenApiString("Pending"),
            new OpenApiString("Dispatched"),
            new OpenApiString("OnScene")
        }
    };

    public static OpenApiObject ContextPacketRequestExample() => new()
    {
        ["fields"] = new OpenApiObject
        {
            ["DisplayName"] = new OpenApiObject
            {
                ["value"] = new OpenApiString("Security Clearance"),
                ["weight"] = new OpenApiInteger(3)
            },
            ["TypeName"] = new OpenApiObject
            {
                ["value"] = new OpenApiString("Dropdown"),
                ["weight"] = new OpenApiInteger(2)
            },
            ["Options"] = new OpenApiObject
            {
                ["value"] = new OpenApiString("Top Secret|Secret|Confidential"),
                ["weight"] = new OpenApiInteger(1)
            }
        },
        ["sequencePath"] = new OpenApiArray
        {
            new OpenApiString("Employee Attributes"),
            new OpenApiString("Certifications")
        },
        ["sequenceWeight"] = new OpenApiInteger(2)
    };

    public static OpenApiObject WeightedRowRequestExample() => new()
    {
        ["CallCategory"] = new OpenApiObject
        {
            ["value"] = new OpenApiString("Emergency"),
            ["weight"] = new OpenApiInteger(10)
        },
        ["DispatcherName"] = new OpenApiObject
        {
            ["value"] = new OpenApiString("Alex"),
            ["weight"] = new OpenApiInteger(1)
        }
    };

    public static OpenApiObject UnbindRequestExample() => new()
    {
        ["boundHex"] = new OpenApiString("0x7E3F1A9C00B4"),
        ["key"] = new OpenApiString("Status"),
        ["expectedValue"] = new OpenApiString("Active")
    };

    public static OpenApiObject BatchSimilarityRequestExample() => new()
    {
        ["queryHex"] = new OpenApiString("0xA10C3F55"),
        ["targets"] = new OpenApiArray
        {
            new OpenApiObject
            {
                ["id"] = new OpenApiString("evt-101"),
                ["hex"] = new OpenApiString("0xB44E1288")
            },
            new OpenApiObject
            {
                ["id"] = new OpenApiString("evt-102"),
                ["hex"] = new OpenApiString("0x0FF12AA9")
            }
        }
    };

    public static OpenApiObject HexResponseExample() => new()
    {
        ["hex"] = new OpenApiString("0xABCDEF0123456789")
    };

    public static OpenApiObject BatchHexResponseExample() => new()
    {
        ["hexVectors"] = new OpenApiArray
        {
            new OpenApiString("0xAAAABBBBCCCC"),
            new OpenApiString("0xDDDDEEEEFFFF")
        }
    };

    public static OpenApiObject SimilarityResponseExample() => new()
    {
        ["similarity"] = new OpenApiDouble(0.9412)
    };

    public static OpenApiObject UnbindResponseExample() => new()
    {
        ["extractedHex"] = new OpenApiString("0x112233445566"),
        ["similarityToExpected"] = new OpenApiDouble(0.9412)
    };

    public static OpenApiArray BatchSimilarityResponseExample() => new()
    {
        new OpenApiObject
        {
            ["id"] = new OpenApiString("evt-101"),
            ["similarity"] = new OpenApiDouble(0.9134)
        },
        new OpenApiObject
        {
            ["id"] = new OpenApiString("evt-102"),
            ["similarity"] = new OpenApiDouble(0.8421)
        }
    };
}
