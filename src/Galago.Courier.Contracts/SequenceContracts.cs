namespace Galago.Courier.Contracts;
public sealed record LockerSequenceState(long NextNumber, bool AutomaticEnabled, long HighestExistingNumber);
public sealed record ConfigureLockerSequenceRequest(long NextNumber, long ExpectedNextNumber, string Reason);
public sealed record ImportLockerRow(string LockerNumber, LockerRequest Data);
public sealed record ImportLockersRequest(IReadOnlyList<ImportLockerRow> Rows, string Reason);
