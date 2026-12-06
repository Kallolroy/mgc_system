using System.ComponentModel.DataAnnotations;

namespace Mgc.Api;

/// <summary>Building details.</summary>
public sealed record BuildingRequest
{
    [Required, MaxLength(30)]
    public required string BuildingCode { get; init; }

    [Required, MaxLength(150)]
    public required string BuildingName { get; init; }

    public bool IsActive { get; init; } = true;
}

/// <summary>Flat details and owning building.</summary>
public sealed record FlatRequest
{
    [Range(1, int.MaxValue)]
    public required int BuildingId { get; init; }

    [Required, MaxLength(30)]
    public required string FlatNumber { get; init; }

    [MaxLength(30)]
    public string? FloorLabel { get; init; }

    public bool IsActive { get; init; } = true;
}

/// <summary>Owner, resident, supplier, or other association contact details.</summary>
public sealed record ContactRequest
{
    [Required, MaxLength(200)]
    public required string FullName { get; init; }

    [MaxLength(40)]
    public string? Phone { get; init; }

    [EmailAddress, MaxLength(254)]
    public string? Email { get; init; }

    [MaxLength(500)]
    public string? MailingAddress { get; init; }

    public bool IsActive { get; init; } = true;
}

/// <summary>Assigns a contact relationship to a flat for a date range.</summary>
public sealed record FlatContactRequest
{
    [Range(1, int.MaxValue)]
    public required int ContactId { get; init; }

    [Required, MaxLength(30)]
    public required string RelationshipType { get; init; }

    public bool IsPrimary { get; init; }
    public required DateOnly StartDate { get; init; }
    public DateOnly? EndDate { get; init; }
}

/// <summary>Billing period definition and opening balance.</summary>
public sealed record BillingPeriodRequest
{
    [Required, MaxLength(50)]
    public required string PeriodName { get; init; }

    public required DateOnly StartDate { get; init; }
    public required DateOnly EndDate { get; init; }
    public bool IsClosed { get; init; }
    public decimal OpeningBalance { get; init; }
}

/// <summary>Configurable financial ledger category.</summary>
public sealed record LedgerCategoryRequest
{
    [Required, MaxLength(100)]
    public required string CategoryName { get; init; }

    [Required, RegularExpression("^(INCOME|EXPENSE)$")]
    public required string EntryType { get; init; }

    public bool IsActive { get; init; } = true;
}

/// <summary>Effective service-charge amount for an association, building, or flat.</summary>
public sealed record ServiceChargeRateRequest
{
    public int? BuildingId { get; init; }
    public int? FlatId { get; init; }
    public IReadOnlyList<int>? FlatIds { get; init; }
    public required DateOnly EffectiveFrom { get; init; }
    public DateOnly? EffectiveTo { get; init; }

    [Range(typeof(decimal), "0", "999999999999999")]
    public required decimal Amount { get; init; }

    [MaxLength(250)]
    public string? Description { get; init; }
}

/// <summary>Allocation of a payment to a billed service-charge period.</summary>
public sealed record PaymentAllocationRequest
{
    [Range(1, long.MaxValue)]
    public required long BillId { get; init; }

    [Range(typeof(decimal), "0.0001", "999999999999999")]
    public required decimal Amount { get; init; }
}

/// <summary>Post a collection against one or more service-charge bills.</summary>
public sealed record ServiceChargePaymentRequest
{
    [Range(1, int.MaxValue)]
    public required int FlatId { get; init; }

    [Range(1, int.MaxValue)]
    public required int BillingPeriodId { get; init; }

    public required DateOnly TransactionDate { get; init; }

    [Range(typeof(decimal), "0.0001", "999999999999999")]
    public required decimal Amount { get; init; }

    [MaxLength(50)]
    public string? ReceiptNumber { get; init; }

    [MaxLength(100)]
    public string? ReferenceNumber { get; init; }

    [MaxLength(1000)]
    public string? Remarks { get; init; }

    public IReadOnlyList<PaymentAllocationRequest>? Allocations { get; init; }
}

/// <summary>Record an income or expense ledger entry.</summary>
public sealed record LedgerEntryRequest
{
    [Required, RegularExpression("^(INCOME|EXPENSE)$")]
    public required string EntryType { get; init; }

    [Required, RegularExpression("^(OTHER_INCOME|EXPENSE)$")]
    public required string SourceType { get; init; }

    public required DateOnly TransactionDate { get; init; }
    public required int BillingPeriodId { get; init; }
    public required int LedgerCategoryId { get; init; }
    public int? FlatId { get; init; }

    [Required, MaxLength(500)]
    public required string Description { get; init; }

    [MaxLength(200)]
    public string? Counterparty { get; init; }

    public DateOnly? ServiceStartDate { get; init; }
    public DateOnly? ServiceEndDate { get; init; }

    [Range(typeof(decimal), "0.0001", "999999999999999")]
    public required decimal Amount { get; init; }

    [MaxLength(50)]
    public string? ReceiptNumber { get; init; }

    [MaxLength(50)]
    public string ReceiptScope { get; init; } = "GENERAL";

    [MaxLength(100)]
    public string? ReferenceNumber { get; init; }

    [MaxLength(1000)]
    public string? Remarks { get; init; }
}

/// <summary>Gas meter assigned to a flat.</summary>
public sealed record GasMeterRequest
{
    public required int FlatId { get; init; }

    [Required, MaxLength(50)]
    public required string MeterNumber { get; init; }

    public required DateOnly ActiveFrom { get; init; }
    public DateOnly? ActiveTo { get; init; }
    public bool IsActive { get; init; } = true;
}

/// <summary>Meter reading captured for a date.</summary>
public sealed record GasReadingRequest
{
    [Range(1, int.MaxValue)]
    public required int MeterId { get; init; }

    public required DateOnly ReadingDate { get; init; }

    [Range(typeof(decimal), "0", "999999999999")]
    public required decimal ReadingValue { get; init; }

    [MaxLength(500)]
    public string? Remarks { get; init; }
}

/// <summary>Gas billing rate and percentage-based system charge.</summary>
public sealed record GasBillingRateRequest
{
    public required DateOnly EffectiveFrom { get; init; }
    public DateOnly? EffectiveTo { get; init; }

    [Range(typeof(decimal), "0", "999999999999")]
    public required decimal UnitPrice { get; init; }

    [Range(typeof(decimal), "0", "100")]
    public required decimal SystemLossPercent { get; init; }

    [MaxLength(250)]
    public string? Description { get; init; }
}

/// <summary>Record payment against one or more gas bills.</summary>
public sealed record GasPaymentRequest
{
    public required int FlatId { get; init; }
    public int? BillingPeriodId { get; init; }
    public required DateOnly TransactionDate { get; init; }

    [Range(typeof(decimal), "0.0001", "999999999999999")]
    public required decimal Amount { get; init; }

    [MaxLength(50)]
    public string? ReceiptNumber { get; init; }

    [MaxLength(100)]
    public string? ReferenceNumber { get; init; }

    [MaxLength(1000)]
    public string? Remarks { get; init; }

    public IReadOnlyList<PaymentAllocationRequest>? Allocations { get; init; }
}

/// <summary>Association employee details.</summary>
public sealed record StaffRequest
{
    [Required, MaxLength(200)]
    public required string FullName { get; init; }

    [MaxLength(100)]
    public string? Position { get; init; }

    [MaxLength(40)]
    public string? Phone { get; init; }

    [EmailAddress, MaxLength(254)]
    public string? Email { get; init; }

    [Required, RegularExpression("^(ACTIVE|INACTIVE|ON_LEAVE)$")]
    public string EmploymentStatus { get; init; } = "ACTIVE";

    public DateOnly? StartDate { get; init; }
    public DateOnly? EndDate { get; init; }
}

/// <summary>Configurable attendance code and whether it counts as present.</summary>
public sealed record AttendanceStatusRequest
{
    [Required, MaxLength(10)]
    public required string AttendanceStatusCode { get; init; }

    [Required, MaxLength(50)]
    public required string StatusName { get; init; }

    public bool IsPresent { get; init; }
    public bool IsActive { get; init; } = true;
}

/// <summary>Attendance mark for one employee on one date.</summary>
public sealed record AttendanceRequest
{
    [Range(1, int.MaxValue)]
    public required int StaffId { get; init; }

    public required DateOnly AttendanceDate { get; init; }

    [Required, MaxLength(10)]
    public required string AttendanceStatusCode { get; init; }

    [MaxLength(500)]
    public string? Remarks { get; init; }
}

/// <summary>Record salary for a staff member and billing period.</summary>
public sealed record SalaryPaymentRequest
{
    [Range(1, int.MaxValue)]
    public required int StaffId { get; init; }

    public required int BillingPeriodId { get; init; }
    public required DateOnly PaymentDate { get; init; }

    [Range(typeof(decimal), "0.0001", "999999999999999")]
    public required decimal Amount { get; init; }

    [MaxLength(100)]
    public string? ReferenceNumber { get; init; }

    [MaxLength(500)]
    public string? Remarks { get; init; }
}

/// <summary>Association inventory item and acquisition details.</summary>
public sealed record InventoryItemRequest
{
    [Required, MaxLength(200)]
    public required string ItemName { get; init; }

    [MaxLength(100)]
    public string? ItemIdentifier { get; init; }

    [Required, RegularExpression("^(PERMANENT|CONSUMABLE)$")]
    public required string ItemType { get; init; }

    [Required, MaxLength(30)]
    public string UnitOfMeasure { get; init; } = "unit";

    [MaxLength(200)]
    public string? Location { get; init; }

    [MaxLength(50)]
    public string? ConditionName { get; init; }

    public DateOnly? AcquiredDate { get; init; }

    [Range(typeof(decimal), "0", "999999999999999")]
    public decimal? AcquisitionCost { get; init; }

    public bool IsActive { get; init; } = true;

    [Range(typeof(decimal), "0", "999999999999")]
    public decimal OpeningQuantity { get; init; }
}

/// <summary>Stock addition, transfer, or disposal movement.</summary>
public sealed record InventoryMovementRequest
{
    [Range(1, int.MaxValue)]
    public required int InventoryItemId { get; init; }

    [Required, RegularExpression("^(ADDITION|TRANSFER|DISPOSAL)$")]
    public required string MovementType { get; init; }

    public required DateOnly MovementDate { get; init; }

    [Range(typeof(decimal), "0.001", "999999999999")]
    public required decimal Quantity { get; init; }

    [MaxLength(200)]
    public string? ResponsiblePerson { get; init; }

    [MaxLength(200)]
    public string? FromLocation { get; init; }

    [MaxLength(200)]
    public string? ToLocation { get; init; }

    [MaxLength(1000)]
    public string? Remarks { get; init; }
}

/// <summary>New account, its role, and any flat-owner scope.</summary>
public sealed record CreateUserRequest
{
    [Required, MaxLength(100)]
    public required string UserName { get; init; }

    [Required, MinLength(12), MaxLength(256)]
    public required string Password { get; init; }

    [Required, MaxLength(200)]
    public required string FullName { get; init; }

    [EmailAddress, MaxLength(254)]
    public string? Email { get; init; }

    [Required, MaxLength(50)]
    public required string RoleName { get; init; }

    public IReadOnlyList<int> FlatIds { get; init; } = [];
}

/// <summary>Account role, enabled state, and owner flat scope.</summary>
public sealed record UpdateUserRequest
{
    public bool IsEnabled { get; init; }

    [Required, MaxLength(50)]
    public required string RoleName { get; init; }

    [MinLength(12), MaxLength(256)]
    public string? NewPassword { get; init; }

    public IReadOnlyList<int> FlatIds { get; init; } = [];
}

/// <summary>Request to send an approved bill notification.</summary>
public sealed record SendNotificationRequest
{
    public required int FlatId { get; init; }
    public int? BillingPeriodId { get; init; }

    [Required, RegularExpression("^(SMS|EMAIL)$")]
    public required string Channel { get; init; }

    [Required, MaxLength(50)]
    public required string MessageType { get; init; }
}
