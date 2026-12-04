namespace Galago.Courier.Contracts;
public sealed record LockerSequenceState(long NextNumber, bool AutomaticEnabled, long HighestExistingNumber);
public sealed record ConfigureLockerSequenceRequest(long NextNumber, long ExpectedNextNumber, string Reason);
public sealed record ImportLockerRow(string LockerNumber, LockerRequest Data);
public sealed record ImportLockersRequest(IReadOnlyList<ImportLockerRow> Rows, string Reason, string? ExcelBase64 = null, bool PreviewOnly = false);
public sealed record HistoricalExcelPreview(int TotalRows, int WithoutCf, int InvalidCf, int DuplicateRows, IReadOnlyList<string> DuplicateCodes, int InvalidRows, int Eligible, int WithValidIdentification, int WithoutIdentification, int InvalidIdentification, int MissingEmail, int MissingPhone, long HighestNumber);
public sealed record HistoricalExcelResult(int Imported, int AlreadyExisting, int HaciendaPending, HistoricalExcelPreview Preview);
