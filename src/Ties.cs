using System;
using System.Reflection;
using System.Windows;
using Microsoft.Web.WebView2.Wpf;

namespace MinimalAi;

/// <summary>
/// The engine's control ties each page to the window it was made in. When the page asks to close
/// (a sign-in window that has finished, say) the control closes that whole window. And when that
/// window closes, the control shuts the page down, even if the page has since moved to another
/// window. Neither suits tabs, so both ties are cut, and the app does the closing itself.
///
/// The ties are private to the control (seen in Microsoft.Web.WebView2.Wpf 1.0.4402.50), so they
/// are found by name. If a later version names them differently nothing here fails: that tie
/// stays, and the control behaves as it ships.
/// </summary>
internal static class Ties
{
    private const BindingFlags Inside = BindingFlags.Instance | BindingFlags.NonPublic;

    /// <summary>
    /// Cut both ties of a page whose engine has started. Says which of the two were found:
    /// the one that closes the window, and the one that follows the window.
    /// </summary>
    public static (bool Closes, bool Follows) Cut(WebView2 view)
    {
        bool closes = false, follows = false;
        try
        {
            object? helper = typeof(WebView2).GetField("m_webview2Base", Inside)?.GetValue(view);
            if (helper == null || view.CoreWebView2 is not { } core) return (false, false);
            Type kind = helper.GetType();

            // "The page asked to close." The control's own listener would close the window.
            var asked = kind.GetMethod("CoreWebView2_WindowCloseRequested", Inside, null,
                new[] { typeof(object), typeof(object) }, null);
            if (asked != null)
            {
                core.WindowCloseRequested -= (EventHandler<object>)Delegate.CreateDelegate(typeof(EventHandler<object>), helper, asked);
                closes = true;
            }

            // "The window I was made in has closed." The control's listener would shut the page.
            var born = kind.GetField("_parentWindow", Inside);
            var gone = kind.GetMethod("ParentWindow_Closed", Inside, null,
                new[] { typeof(object), typeof(EventArgs) }, null);
            if (born != null && gone != null && typeof(Window).IsAssignableFrom(born.FieldType))
            {
                if (born.GetValue(helper) is Window window)
                    window.Closed -= (EventHandler)Delegate.CreateDelegate(typeof(EventHandler), helper, gone);
                born.SetValue(helper, null);
                follows = true;
            }
        }
        catch (Exception) { }
        return (closes, follows);
    }
}
