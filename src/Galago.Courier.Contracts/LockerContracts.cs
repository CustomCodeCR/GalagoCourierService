namespace Galago.Courier.Contracts;
public sealed record LockerRequest(string Identification, string Executive, string Name, string Email, string Phone, string Address1USA, string Address2USA, string PhoneUSA, string PostalCodeUSA, string? SjoAccountNumber = null, string? CityUSA = null, string? StateUSA = null);
public sealed record HaciendaTaxpayer(string Identification, string Name, string? IdentificationType);
public sealed record LockerPage(int Page, int PageSize, int Total, object Items);
