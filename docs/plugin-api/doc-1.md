# `doc/1`

- `IDocument`: `Id, DisplayName, Origin (VirtualPath), FormatId, ReadOnly, Sha256, Bytes (IByteBuffer), Undo
  (IUndoStack), Annotations (IAnnotations), Parent, Selection`, events `Changed(ByteRange)`,
  `AnnotationsChanged(AnnotationKind)` on the UI thread.
- `IByteBuffer`: piece table with copy-on-write; `Insert`/`Delete` refused when `FixedSize`. Over 256 MiB: mapped on
  desktop, read-only on phones until the user confirms editing (owner D5).
- One undo/redo stack per document with named transactions (`Begin(name)`) shared by all views.
- Annotations: `symbol | section | code-region | xref | comment | bookmark | type | function | structure`, each with
  its source plug-in id. Stored in app storage keyed by the file SHA-256, with "export notes next to the file"
  (`ExportNextToFileAsync`, owner D4).
- Child documents for container entries; saving a child dirties the parent.
- `IDocumentSaver` is the only write path: `SaveAsync` (`.bak` first, atomic temp+rename), `SaveAsAsync`,
  `RepackAsync` (repacked APK/IPA flagged unsigned), `ComputeDiff` (`Diff` = ranges + original/new hashes),
  `ExportPatchAsync(exporterId)`.
- Contracts: `IDocumentView`, `IAnalyzer` (read-only, off UI thread, `AnalyzerBudget`, progress, cancel),
  `IContainer`, `IExporter`, `IExternalTool`, `IDisassemblerHost` (alias forwarding to `IRe`).
