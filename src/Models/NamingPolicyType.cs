using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Serialization;
using EventStorage.Converters;

namespace EventStorage.Models;

public enum NamingPolicyType
{
    PascalCase,
    CamelCase,
    SnakeCaseLower,
    SnakeCaseUpper,
    KebabCaseLower,
    KebabCaseUpper
}

public struct NamingPolicyTypeNames
{
    public const string PascalCase = nameof(NamingPolicyType.PascalCase);
    public const string CamelCase = nameof(NamingPolicyType.CamelCase);
    public const string SnakeCaseLower = nameof(NamingPolicyType.SnakeCaseLower);
    public const string SnakeCaseUpper = nameof(NamingPolicyType.SnakeCaseUpper);
    public const string KebabCaseLower = nameof(NamingPolicyType.KebabCaseLower);
    public const string KebabCaseUpper = nameof(NamingPolicyType.KebabCaseUpper);
    
    /// <summary>
    /// Shared read-only options per naming policy, so System.Text.Json's metadata cache is built once per policy
    /// instead of once per event.
    /// </summary>
    private static readonly ConcurrentDictionary<string, JsonSerializerOptions> SharedJsonSerializers = new();

    /// <summary>
    /// Gets a shared, read-only JsonSerializerOptions for the naming policy. Unknown or missing naming policies
    /// share the <see cref="PascalCase"/> options, since both resolve to no naming policy.
    /// </summary>
    public static JsonSerializerOptions GetSharedJsonSerializer(string namingPolicyType)
    {
        var key = GetEventNamingPolicy(namingPolicyType) is null ? PascalCase : namingPolicyType;
        return SharedJsonSerializers.GetOrAdd(key, static policy =>
        {
            var options = CreateJsonSerializer(policy);
            options.MakeReadOnly(populateMissingResolver: true);
            return options;
        });
    }

    /// <summary>
    /// Create a JsonSerializerOptions to use on naming police for serializing and deserializing properties of Event
    /// </summary>
    public static JsonSerializerOptions CreateJsonSerializer(string namingPolicyType)
    {
        var jsonSerializerOptions = new JsonSerializerOptions
        {
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            PropertyNamingPolicy = GetEventNamingPolicy(namingPolicyType)
        };

        foreach (var converter in EventJsonConverters.All)
            jsonSerializerOptions.Converters.Add(converter);

        return jsonSerializerOptions;
    }
    
    /// <summary>
    /// Create a JsonSerializerOptions to use on naming police for serializing and deserializing properties of Event 
    /// </summary>
    public static JsonNamingPolicy GetEventNamingPolicy(string namingPolicyType)
    {
        switch (namingPolicyType)
        {
            case CamelCase:
                return JsonNamingPolicy.CamelCase;
            case SnakeCaseLower:
                return JsonNamingPolicy.SnakeCaseLower;
            case SnakeCaseUpper:
                return JsonNamingPolicy.SnakeCaseUpper;
            case KebabCaseLower:
                return JsonNamingPolicy.KebabCaseLower;
            case KebabCaseUpper:
                return JsonNamingPolicy.KebabCaseUpper;
            default:
                return null;
        }
    }
}