using System.Text.Json.Serialization;
using Matinee.Jellyfin.Dto;

namespace Matinee.Jellyfin;

[JsonSourceGenerationOptions(PropertyNameCaseInsensitive = true)]
[JsonSerializable(typeof(AuthenticateByNameRequest))]
[JsonSerializable(typeof(QuickConnectAuthenticateRequest))]
[JsonSerializable(typeof(AuthenticationResultDto))]
[JsonSerializable(typeof(QuickConnectResultDto))]
[JsonSerializable(typeof(ItemsResultDto))]
[JsonSerializable(typeof(List<ItemDto>))]
[JsonSerializable(typeof(ItemFullDto))]
[JsonSerializable(typeof(MediaSegmentsResultDto))]
[JsonSerializable(typeof(PlaybackReportDto))]
internal sealed partial class JellyfinJsonContext : JsonSerializerContext;
