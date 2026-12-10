using System;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Platform.Storage;

namespace SubfinderGUI.Services;

/// <summary>
/// 系统文件对话框，避免视图模型直接依赖窗口类型。
/// </summary>
public interface IDialogService
{
    /// <summary>绑定宿主窗口，必须在首次使用前调用。</summary>
    void Attach(Window window);

    /// <summary>选择可执行文件。</summary>
    Task<string?> PickExecutableAsync(string title);

    /// <summary>选择文本文件。</summary>
    Task<string?> PickTextFileAsync(string title);

    /// <summary>选择保存位置。</summary>
    Task<string?> PickSaveFileAsync(string title, string suggestedName, string extension);

    /// <summary>选择保存位置，可选 txt / csv / jsonl。</summary>
    Task<string?> PickDataFileAsync(string title, string suggestedName);

    /// <summary>在资源管理器中定位文件。</summary>
    void RevealInExplorer(string path);
}

/// <inheritdoc />
public sealed class DialogService : IDialogService
{
    #region Fields

    private Window? _owner;

    #endregion

    #region Public Methods

    public void Attach(Window window) => _owner = window;

    public async Task<string?> PickExecutableAsync(string title)
    {
        if (_owner?.StorageProvider is not { } provider)
        {
            return null;
        }

        var files = await provider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = title,
            AllowMultiple = false,
            FileTypeFilter =
            [
                new FilePickerFileType("Executable") { Patterns = ["*.exe"] },
                FilePickerFileTypes.All
            ]
        });

        return files.Count > 0 ? files[0].TryGetLocalPath() : null;
    }

    public async Task<string?> PickTextFileAsync(string title)
    {
        if (_owner?.StorageProvider is not { } provider)
        {
            return null;
        }

        var files = await provider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = title,
            AllowMultiple = false,
            FileTypeFilter =
            [
                new FilePickerFileType("Text") { Patterns = ["*.txt", "*.lst", "*.csv"] },
                FilePickerFileTypes.All
            ]
        });

        return files.Count > 0 ? files[0].TryGetLocalPath() : null;
    }

    public async Task<string?> PickSaveFileAsync(string title, string suggestedName, string extension)
    {
        if (_owner?.StorageProvider is not { } provider)
        {
            return null;
        }

        var file = await provider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = title,
            SuggestedFileName = suggestedName,
            DefaultExtension = extension,
            FileTypeChoices = [new FilePickerFileType(extension.ToUpperInvariant()) { Patterns = [$"*.{extension}"] }]
        });

        return file?.TryGetLocalPath();
    }

    public async Task<string?> PickDataFileAsync(string title, string suggestedName)
    {
        if (_owner?.StorageProvider is not { } provider)
        {
            return null;
        }

        var file = await provider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = title,
            SuggestedFileName = suggestedName,
            DefaultExtension = "txt",
            FileTypeChoices =
            [
                new FilePickerFileType("Plain text") { Patterns = ["*.txt"] },
                new FilePickerFileType("CSV") { Patterns = ["*.csv"] },
                new FilePickerFileType("JSONL") { Patterns = ["*.jsonl"] }
            ]
        });

        return file?.TryGetLocalPath();
    }

    public void RevealInExplorer(string path)
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = $"/select,\"{path}\"",
                UseShellExecute = true
            });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            // 无法定位时保持静默，不影响主流程。
        }
    }

    #endregion
}

/// <summary>
/// 剪贴板写入。
/// </summary>
public interface IClipboardService
{
    /// <summary>绑定宿主窗口，必须在首次使用前调用。</summary>
    void Attach(TopLevel topLevel);

    /// <summary>写入文本。</summary>
    Task SetTextAsync(string text);
}

/// <inheritdoc />
public sealed class ClipboardService : IClipboardService
{
    #region Fields

    private TopLevel? _topLevel;

    #endregion

    #region Public Methods

    public void Attach(TopLevel topLevel) => _topLevel = topLevel;

    public async Task SetTextAsync(string text)
    {
        if (_topLevel?.Clipboard is { } clipboard && !string.IsNullOrEmpty(text))
        {
            await clipboard.SetTextAsync(text);
        }
    }

    #endregion
}
