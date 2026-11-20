namespace Matinee.App.Platform;

/// <summary>Keeps the PC and the screen from sleeping while a video plays. Called on the UI thread only.</summary>
public interface IKeepAwake
{
    void Set(bool awake);
}
