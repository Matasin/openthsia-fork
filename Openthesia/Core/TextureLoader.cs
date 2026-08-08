using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using Veldrid;

namespace Openthesia.Core;

/// <summary>
/// Decodes the app's own embedded PNGs into Veldrid textures.
///
/// Veldrid.ImageSharp does this too, but it is compiled against ImageSharp 1.0 and cannot be moved
/// off it: the current ImageSharp no longer has the method it calls, so the old one has to be kept,
/// and that one carries seven published decoder vulnerabilities. Six images with known dimensions is
/// not much to decode, and doing it here is what lets the current ImageSharp be used at all.
/// </summary>
public static class TextureLoader
{
    public static Texture FromPng(GraphicsDevice graphicsDevice, byte[] png)
    {
        using var image = Image.Load<Rgba32>(png);

        /* One mip level: every one of these is drawn at or above its own size, and ImageSharpTexture
           generated a full chain regardless. */
        var texture = graphicsDevice.ResourceFactory.CreateTexture(TextureDescription.Texture2D(
            (uint)image.Width, (uint)image.Height, mipLevels: 1, arrayLayers: 1,
            PixelFormat.R8_G8_B8_A8_UNorm, TextureUsage.Sampled));

        var pixels = new Rgba32[image.Width * image.Height];
        image.CopyPixelDataTo(pixels);
        graphicsDevice.UpdateTexture(texture, pixels, 0, 0, 0,
            (uint)image.Width, (uint)image.Height, 1, 0, 0);

        return texture;
    }
}
