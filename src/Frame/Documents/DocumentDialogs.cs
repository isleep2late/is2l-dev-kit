namespace Isleep2late.Files.Services.Documents;

public static class DocumentDialogs
{
	public static bool ProofUnwired;

	public static void Wire(DocumentService service, Func<CancellationToken, Task<string?>> pickPath, Func<string, Task<string?>> savePath, Func<string, Task>? written = null)
	{
		ArgumentNullException.ThrowIfNull(service);
		ArgumentNullException.ThrowIfNull(pickPath);
		ArgumentNullException.ThrowIfNull(savePath);
		if (ProofUnwired)
			return;
		service.Picker = async ct => await pickPath(ct) is { Length: > 0 } path && File.Exists(path) ? new FileByteSource(path) : null;
		service.Saver.AskSavePath = d => savePath(FilesWorkbench.SafeName(d.DisplayName));
		service.Saver.AskExportPath = (_, name) => savePath(name);
		service.Saver.Written = written;
	}
}
