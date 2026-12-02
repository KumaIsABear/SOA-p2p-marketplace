using System.ComponentModel.DataAnnotations;

namespace Admin.API.Application.DTOs;

public sealed record GameDto(
    Guid GameId,
    string GameCode,
    string Name,
    bool IsActive,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt
);

public sealed record CreateGameRequest(
    [param: Required, MaxLength(64)] string GameCode,
    [param: Required, MaxLength(200)] string Name,
    bool IsActive = true
);

public sealed record UpdateGameRequest(
    [param: MaxLength(200)] string? Name = null,
    bool? IsActive = null
);

public sealed record PlatformFeeConfigDto(
    int FeeBasisPoints,
    decimal FeePercent,
    long Version,
    DateTimeOffset UpdatedAt
);

public sealed record UpdatePlatformFeeRequest(
    [param: Required] int? FeeBasisPoints,
    [param: MaxLength(500)] string? Reason = null,
    long? ExpectedVersion = null
);

public sealed record PlatformFeeAuditDto(
    Guid AuditId,
    Guid ActorId,
    int FeeBasisPoints,
    decimal FeePercent,
    long Version,
    string Reason,
    DateTimeOffset CreatedAt
);

public sealed record ResolveDisputeRequest(
    [param: Required] string Decision,
    [param: Required, MaxLength(500)] string Reason
);

public sealed record InternalResolveDisputeRequest(
    string Decision,
    string Reason,
    Guid ActorId,
    Guid OperationId
);