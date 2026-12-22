using System.Windows;

namespace IrisToys;

internal static class ClipboardText
{
    public static bool TryCopy(string text)
    {
        try
        {
            Clipboard.SetText(text);
            return true;
        }
        catch (System.Runtime.InteropServices.ExternalException)
        {
            return false; // outro programa está segurando a área de transferência
        }
    }
}
