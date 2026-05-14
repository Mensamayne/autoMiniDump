namespace AutoMiniDump;

internal sealed record DumpCandidate(string Path, DumpKind Kind, long SizeBytes, DateTime LastWriteUtc);
