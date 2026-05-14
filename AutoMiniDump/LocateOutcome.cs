namespace AutoMiniDump;

internal enum LocateFailureReason
{
    None,
    NoDumpFound,
    FullDumpTooLarge,
    InvalidExplicitPath,
}

internal readonly record struct LocateResult(DumpCandidate? Dump, LocateFailureReason Failure);
