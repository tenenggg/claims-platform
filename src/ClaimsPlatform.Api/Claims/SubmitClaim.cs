using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using ClaimsPlatform.Api.Reference;
using FluentValidation;

namespace ClaimsPlatform.Api.Claims;

// Fields are nullable so a missing value is reported as a validation error, not a default.
public sealed record SubmitClaimRequest(
    string? MarketCode,
    ClaimLine? Line,
    IncidentType? IncidentType,
    DateOnly? IncidentDate,
    string? Description,
    string? Location,
    decimal? AmountClaimed,
    string? PolicyNumber,
    string? VehicleRegistration,
    string? PropertyAddress);

public sealed class SubmitClaimValidator : AbstractValidator<SubmitClaimRequest>
{
    public const int MaxDescriptionLength = 2000;
    public const int MaxLocationLength = 200;
    public const int MaxPolicyNumberLength = 50;
    public const int MaxVehicleRegistrationLength = 20;
    public const int MaxPropertyAddressLength = 200;

    public SubmitClaimValidator(IReadOnlyCollection<Market> markets, TimeProvider clock)
    {
        RuleFor(r => r.MarketCode)
            .NotEmpty()
            .Must(code => markets.Any(m => m.Code == code)).WithMessage("Unknown market.")
            .When(r => !string.IsNullOrEmpty(r.MarketCode), ApplyConditionTo.CurrentValidator);

        RuleFor(r => r.Line).NotNull();

        RuleFor(r => r.IncidentType)
            .NotNull()
            .Must((r, type) => type!.Value.BelongsTo(r.Line!.Value))
            .WithMessage(r => $"Incident type does not belong to the {r.Line} line.")
            .When(r => r.Line is not null && r.IncidentType is not null, ApplyConditionTo.CurrentValidator);

        RuleFor(r => r.IncidentDate)
            .NotNull()
            .Must((r, date) => date!.Value <= markets.Single(m => m.Code == r.MarketCode).Today(clock))
            .WithMessage("Incident date can't be in the future.")
            .When(r => r.IncidentDate is not null && markets.Any(m => m.Code == r.MarketCode), ApplyConditionTo.CurrentValidator);

        RuleFor(r => r.Description).NotEmpty().MaximumLength(MaxDescriptionLength);
        RuleFor(r => r.Location).NotEmpty().MaximumLength(MaxLocationLength);

        RuleFor(r => r.AmountClaimed)
            .NotNull()
            .GreaterThan(0)
            .PrecisionScale(18, 2, ignoreTrailingZeros: true);

        RuleFor(r => r.PolicyNumber).NotEmpty().MaximumLength(MaxPolicyNumberLength);

        RuleFor(r => r.VehicleRegistration).NotEmpty()
            .When(r => r.Line == ClaimLine.Motor)
            .WithMessage("Vehicle registration is required for motor claims.");

        RuleFor(r => r.PropertyAddress).NotEmpty()
            .When(r => r.Line == ClaimLine.Property)
            .WithMessage("Property address is required for property claims.");

        // Checked whatever the line, so an over-long value is never accepted (even if it would be dropped).
        RuleFor(r => r.VehicleRegistration).MaximumLength(MaxVehicleRegistrationLength);
        RuleFor(r => r.PropertyAddress).MaximumLength(MaxPropertyAddressLength);
    }
}

// Fingerprint of a submission, used to tell a true retry from a reused key with a different body.
public static class RequestHash
{
    private static readonly JsonSerializerOptions Options = new()
    {
        Converters = { new JsonStringEnumConverter() },
    };

    public static string Of(SubmitClaimRequest request)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(request, Options);
        return Convert.ToHexStringLower(SHA256.HashData(bytes));
    }
}
