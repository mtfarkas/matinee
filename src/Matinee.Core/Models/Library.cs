namespace Matinee.Core;

public enum LibraryKind { Movies, Shows, Other }

public sealed record MediaLibrary(string Id, string Name, LibraryKind Kind);
