namespace Matinee.Jellyfin.Dto;

/// <summary>A BaseItemPerson: one cast or crew entry of an item. <see cref="Type"/> is "Actor", "Director", ….</summary>
internal sealed record PersonDto(string? Id, string? Name, string? Role, string? Type, string? PrimaryImageTag);

/// <summary>A studio (NameGuidPair).</summary>
internal sealed record NamedDto(string? Name, string? Id);

/// <summary>A remote trailer (MediaUrl).</summary>
internal sealed record MediaUrlDto(string? Url, string? Name);
