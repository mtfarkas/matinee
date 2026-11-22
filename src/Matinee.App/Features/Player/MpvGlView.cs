using Avalonia.OpenGL;
using Avalonia.OpenGL.Controls;
using Matinee.Mpv;

namespace Matinee.App.Features.Player;

/// <summary>The Linux video view: mpv renders into this OpenGL control through its render API.</summary>
public sealed class MpvGlView : OpenGlControlBase
{
    /// <summary>Creates mpv's render context on this view's GL context.</summary>
    public Task AttachAsync(OpenGlSurface surface) => throw new NotImplementedException();

    /// <summary>Frees the render context; false when it couldn't be freed in time.</summary>
    public Task<bool> DetachAsync() => throw new NotImplementedException();

    protected override void OnOpenGlRender(GlInterface gl, int fb)
    {
    }
}
