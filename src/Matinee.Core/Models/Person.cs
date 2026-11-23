namespace Matinee.Core;

public enum PersonKind { Actor, GuestStar, Director, Writer }

/// <summary>Someone in an item's cast or crew. <see cref="Role"/> is what the page shows under the name: the character
/// for the cast ("Evelyn Abbott"), the jobs for the crew ("Director, Writer"); null when the server gave none.
/// <see cref="Photo"/> is the person's own primary image.</summary>
public sealed record Person(string Id, string Name, PersonKind Kind, string? Role, ImageRef? Photo)
{
    public bool IsCast => Kind is PersonKind.Actor or PersonKind.GuestStar;
}
