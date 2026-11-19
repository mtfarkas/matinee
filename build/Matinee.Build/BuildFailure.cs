namespace Matinee.Build;

/// <summary>A reportable failure of a build command: its message is printed and the command exits nonzero.</summary>
internal sealed class BuildFailure(string message) : Exception(message);
