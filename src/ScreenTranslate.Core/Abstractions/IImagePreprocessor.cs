using System.Drawing;
using ScreenTranslate.Core.Imaging;

namespace ScreenTranslate.Core.Abstractions;

public interface IImagePreprocessor
{
    /// <summary>Produces an OCR-ready grayscale copy of <paramref name="source"/>. The caller keeps ownership of the source bitmap.</summary>
    ProcessedImage Process(Bitmap source);
}
