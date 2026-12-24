using Foundation;
using UIKit;
using UniformTypeIdentifiers;

namespace OpenHabitTracker.Blazor.Maui;

public partial class OpenFile
{
    // The picker references its delegate only weakly.
    private PickerDelegate? _pickerDelegate;

    // MAUI's picker also answers with no file when its presentation delegate is garbage collected,
    // which can happen after the picker has closed, while MAUI still waits for access to the picked file, and the file is then lost.
    partial void PickFile(ref Task<FileResult?>? pick)
    {
        pick = PickCopy();
    }

    // The system copies the picked file into the app's temporary folder, so it is read without a security scope.
    private async Task<FileResult?> PickCopy()
    {
        _pickerDelegate = new();

        using UIDocumentPickerViewController picker = new([UTTypes.Item], asCopy: true);
        picker.Delegate = _pickerDelegate;

        Platform.GetCurrentUIViewController()?.PresentViewController(picker, true, null);

        NSUrl? url = await _pickerDelegate.PickedUrl;

        return url?.Path is string path ? new FileResult(path) : null;
    }

    private sealed class PickerDelegate : UIDocumentPickerDelegate
    {
        private readonly TaskCompletionSource<NSUrl?> _picked = new();

        public Task<NSUrl?> PickedUrl => _picked.Task;

        public override void DidPickDocument(UIDocumentPickerViewController controller, NSUrl[] urls)
        {
            _picked.TrySetResult(urls.FirstOrDefault());
        }

        public override void WasCancelled(UIDocumentPickerViewController controller)
        {
            _picked.TrySetResult(null);
        }
    }
}
