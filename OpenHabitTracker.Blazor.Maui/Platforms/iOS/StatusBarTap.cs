using CoreGraphics;
using UIKit;
using WebKit;

namespace OpenHabitTracker.Blazor.Maui;

// A tap on the status bar scrolls a UIScrollView to the top, and none of the page's can take it:
// the WKWebView's own scroll view never scrolls, because the page scrolls inside .parent-row, or in its columns from 768 px wide,
// and WebKit turns scrollsToTop off on the scroll view of every overflow scroller.
// So an empty scroll view behind the page takes the tap and scrolls the page's scroll containers from script.
// The tap carries no position, so every column scrolls, not only the one under the tap.
public sealed class StatusBarTap
{
    private const string ScrollPageToTop = "document.querySelectorAll('.parent-row, .child-column').forEach(element => element.scrollTo({ top: 0, behavior: 'smooth' }));";

    private readonly WKWebView _webView;

    public StatusBarTap(WKWebView webView)
    {
        _webView = webView;

        // iOS ignores the tap while more than one scroll view on the screen takes it.
        _webView.ScrollView.ScrollsToTop = false;

        TapTarget tapTarget = new()
        {
            Frame = _webView.Bounds,
            AutoresizingMask = UIViewAutoresizing.FlexibleDimensions,
            ScrollsToTop = true,
            ShouldScrollToTop = OnStatusBarTap
        };

        _webView.InsertSubview(tapTarget, 0);
    }

    // Declines the scroll, so the target stays scrolled down and takes the next tap too.
    private bool OnStatusBarTap(UIScrollView scrollView)
    {
        _webView.EvaluateJavaScript(ScrollPageToTop, (_, _) => { });

        return false;
    }

    // Kept scrolled down in content twice its height, so a status bar tap has a top to scroll it to, whatever size the page is turned or resized to.
    private sealed class TapTarget : UIScrollView
    {
        public override void LayoutSubviews()
        {
            base.LayoutSubviews();

            CGSize contentSize = new(Bounds.Width, Bounds.Height * 2);

            if (ContentSize == contentSize)
                return;

            ContentSize = contentSize;
            ContentOffset = new CGPoint(0, Bounds.Height);
        }
    }
}
