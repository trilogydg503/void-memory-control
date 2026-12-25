namespace VoidMemoryControl.Core.Clipboard;

public enum ClipboardWriteResult { Copied, Unavailable }

/// <summary>Write-only, user-invoked text clipboard boundary. Never reads or backs up clipboard contents.</summary>
public interface ITextClipboard
{
    /// <summary>Copies plain text without blocking the caller; cancellation is cooperative.</summary>
    Task<ClipboardWriteResult> WriteTextAsync(string text, CancellationToken cancellationToken = default);
}
