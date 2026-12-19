using System.Text.Json;
using System.Text.Json.Serialization;
using SolSharp.Rpc.Models.Parsed;
using SolSharp.Rpc.Protocol;

namespace SolSharp.Rpc.Models;

[JsonConverter(typeof(SimulationInnerInstructionSetJsonConverter))]
internal sealed record SimulationInnerInstructionSet
{
    public IReadOnlyList<ParsedInnerInstructions>? Parsed { get; init; }

    public IReadOnlyList<InnerInstructionGroup>? Compiled { get; init; }
}

internal sealed class SimulationInnerInstructionSetJsonConverter : JsonConverter<SimulationInnerInstructionSet>
{
    public override SimulationInnerInstructionSet Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        using var document = JsonDocument.ParseValue(ref reader);
        var root = document.RootElement;
        if (root.ValueKind is not JsonValueKind.Array)
            throw new JsonException("Simulation inner instructions must be an array.");

        bool? compiled = null;
        foreach (var group in root.EnumerateArray())
        {
            if (group.ValueKind is not JsonValueKind.Object ||
                !group.TryGetProperty("instructions", out var instructions) || instructions.ValueKind is not JsonValueKind.Array)
            {
                throw new JsonException("A simulation inner-instruction group must carry an instructions array.");
            }

            foreach (var instruction in instructions.EnumerateArray())
            {
                if (instruction.ValueKind is not JsonValueKind.Object)
                    throw new JsonException("A simulation inner instruction must be an object.");

                var isCompiled = instruction.TryGetProperty("programIdIndex", out _);
                if (isCompiled && (instruction.TryGetProperty("programId", out _) ||
                    instruction.TryGetProperty("program", out _) || instruction.TryGetProperty("parsed", out _)))
                {
                    throw new JsonException("A simulation instruction cannot combine compiled and parsed fields.");
                }

                if (compiled is { } previous && previous != isCompiled)
                    throw new JsonException("Simulation inner instructions cannot mix compiled and parsed encodings.");

                compiled = isCompiled;
            }
        }

        return compiled is true
            ? new() { Compiled = root.Deserialize(options.GetTypeInfo<IReadOnlyList<InnerInstructionGroup>>()) }
            : new() { Parsed = root.Deserialize(options.GetTypeInfo<IReadOnlyList<ParsedInnerInstructions>>()) };
    }

    public override void Write(Utf8JsonWriter writer, SimulationInnerInstructionSet value, JsonSerializerOptions options)
    {
        if (value.Compiled is { } compiled)
            JsonSerializer.Serialize(writer, compiled, options.GetTypeInfo<IReadOnlyList<InnerInstructionGroup>>());
        else if (value.Parsed is { } parsed)
            JsonSerializer.Serialize(writer, parsed, options.GetTypeInfo<IReadOnlyList<ParsedInnerInstructions>>());
        else
            writer.WriteNullValue();
    }
}
