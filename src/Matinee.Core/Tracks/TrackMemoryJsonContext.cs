using System.Text.Json.Serialization;

namespace Matinee.Core.Tracks;

[JsonSourceGenerationOptions(WriteIndented = true, UseStringEnumConverter = true)]
[JsonSerializable(typeof(Dictionary<string, TrackPreference>))]
internal sealed partial class TrackMemoryJsonContext : JsonSerializerContext;
