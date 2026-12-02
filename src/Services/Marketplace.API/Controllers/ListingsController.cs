using System.Security.Claims;
using Marketplace.API.Application.Common;
using Marketplace.API.Application.DTOs;
using Marketplace.API.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Marketplace.API.Controllers;

[ApiController]
[Route("api/v1/marketplace")]
[Authorize(Roles = "Player")]
public sealed class ListingsController : ControllerBase
{
    private readonly IListingCommandService _listingService;
    private readonly ICatalogQueryService _catalogService;
    private readonly IPurchaseService _purchaseService;

    public ListingsController(
        IListingCommandService listingService,
        ICatalogQueryService catalogService,
        IPurchaseService purchaseService)
    {
        _listingService = listingService;
        _catalogService = catalogService;
        _purchaseService = purchaseService;
    }

    [HttpPost("listings")]
    public async Task<ActionResult<ListingDto>> CreateListing(
        [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
        [FromBody] CreateListingRequest request,
        CancellationToken ct)
    {
        var sellerId = GetCurrentUserId();
        var outcome = await _listingService.CreateListingAsync(sellerId, idempotencyKey ?? string.Empty, request, ct);
        Response.Headers.Location = $"/api/v1/marketplace/listings/{outcome.Listing.ListingId:D}";
        return StatusCode(outcome.StatusCode, outcome.Listing);
    }

    [HttpDelete("listings/{listingId:guid}")]
    public async Task<ActionResult<CancelListingResultDto>> CancelListing(
        [FromRoute] Guid listingId,
        CancellationToken ct)
    {
        var sellerId = GetCurrentUserId();
        var result = await _listingService.CancelListingAsync(sellerId, listingId, ct);
        return Ok(result);
    }

    [HttpPost("listings/{listingId:guid}/purchase")]
    public async Task<ActionResult<PurchaseAcceptedDto>> Purchase(
        [FromRoute] Guid listingId,
        [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
        CancellationToken ct)
    {
        var buyerId = GetCurrentUserId();
        var result = await _purchaseService.PurchaseListingAsync(buyerId, listingId, idempotencyKey ?? string.Empty, ct);
        Response.Headers.Location = result.StatusUrl;
        return Accepted(result);
    }

    [HttpPost("listings/{listingId:guid}/bids")]
    public async Task<ActionResult<PlaceBidOutcome>> PlaceBid(
        [FromRoute] Guid listingId,
        [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
        [FromBody] PlaceBidRequest request,
        CancellationToken ct)
    {
        var bidderId = GetCurrentUserId();
        var outcome = await _listingService.PlaceBidAsync(bidderId, listingId, idempotencyKey ?? string.Empty, request, ct);
        return StatusCode(outcome.StatusCode, new { outcome.Bid, outcome.Listing });
    }

    [HttpGet("listings/{listingId:guid}/bids")]
    public async Task<ActionResult<IReadOnlyList<BidDto>>> GetBids(
        [FromRoute] Guid listingId,
        CancellationToken ct)
    {
        var requesterId = GetCurrentUserId();
        var bids = await _listingService.GetBidsAsync(requesterId, listingId, ct);
        return Ok(bids);
    }

    [HttpGet("listings")]
    public async Task<ActionResult<ListingPageDto>> SearchListings(
        [FromQuery] string? q = null,
        [FromQuery] Guid? gameId = null,
        [FromQuery] string? listingType = null,
        [FromQuery] long? minPrice = null,
        [FromQuery] long? maxPrice = null,
        [FromQuery] string? sort = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        var requesterId = GetCurrentUserId();
        var result = await _catalogService.SearchListingsAsync(requesterId, q, gameId, listingType, minPrice, maxPrice, sort, page, pageSize, ct);
        return Ok(result);
    }

    [HttpGet("listings/{listingId:guid}")]
    public async Task<ActionResult<ListingDto>> GetListing(
        [FromRoute] Guid listingId,
        CancellationToken ct)
    {
        var requesterId = GetCurrentUserId();
        var result = await _listingService.GetListingAsync(requesterId, listingId, ct);
        return Ok(result);
    }

    [HttpGet("my-listings")]
    public async Task<ActionResult<ListingPageDto>> GetMyListings(
        [FromQuery] string? status = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        var sellerId = GetCurrentUserId();
        var result = await _listingService.GetMyListingsAsync(sellerId, status, page, pageSize, ct);
        return Ok(result);
    }

    private Guid GetCurrentUserId()
    {
        var sub = User.FindFirstValue("sub");
        if (!Guid.TryParse(sub, out var userId) || userId == Guid.Empty)
            throw new MarketplaceApiException(401, MarketplaceErrorCodes.Unauthenticated, "Authenticated token is missing a valid user subject.");
        return userId;
    }
}