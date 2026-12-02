using System.Text.RegularExpressions;
using Marketplace.API.Application.DTOs;
using Marketplace.API.Application.Interfaces;
using Marketplace.API.Application.Options;
using Marketplace.API.Domain.Services;
using Marketplace.Contracts.V1;
using Microsoft.Extensions.Options;
using MongoDB.Bson;
using MongoDB.Driver;

namespace Marketplace.API.Infrastructure.ReadModel;

public sealed class MongoCatalogProjectionStore : ICatalogProjectionStore
{
    private readonly IMongoCollection<CatalogListingDocument> _collection;
    private readonly ILogger<MongoCatalogProjectionStore> _logger;

    public MongoCatalogProjectionStore(
        IMongoDatabase database,
        IOptions<MongoDbOptions> options,
        ILogger<MongoCatalogProjectionStore> logger)
    {
        _collection = database.GetCollection<CatalogListingDocument>(options.Value.CatalogCollectionName);
        _logger = logger;
    }

    public async Task EnsureIndexesAsync(CancellationToken ct)
    {
        var keys = Builders<CatalogListingDocument>.IndexKeys;
        var models = new List<CreateIndexModel<CatalogListingDocument>>
        {
            new(keys.Ascending(x => x.Status).Ascending(x => x.EffectivePrice).Ascending(x => x.Id)),
            new(keys.Ascending(x => x.Status).Descending(x => x.CreatedAt).Descending(x => x.Id)),
            new(keys.Ascending(x => x.Status).Ascending(x => x.GameId).Ascending(x => x.ListingType)),
            new(keys.Ascending(x => x.Status).Ascending(x => x.ListingType).Ascending(x => x.EndsAt)),
            new(keys.Ascending(x => x.SellerId).Ascending(x => x.Status))
        };

        await _collection.Indexes.CreateManyAsync(models, ct);
    }

    public async Task<bool> UpsertAsync(ListingSnapshot snapshot, CancellationToken ct)
    {
        var id = snapshot.ListingId.ToString("D");
        var effectivePrice = snapshot.ListingType == ListingType.Auction
            ? (snapshot.CurrentHighestBid ?? snapshot.StartingPrice)
            : snapshot.UnitPrice;

        var filter = Builders<CatalogListingDocument>.Filter.And(
            Builders<CatalogListingDocument>.Filter.Eq(x => x.Id, id),
            Builders<CatalogListingDocument>.Filter.Lt(x => x.Version, snapshot.Version),
            Builders<CatalogListingDocument>.Filter.Nin(x => x.Status, CatalogProjectionGuard.TerminalStatusNames)
        );

        var update = Builders<CatalogListingDocument>.Update
            .SetOnInsert(x => x.Id, id)
            .Set(x => x.Version, snapshot.Version)
            .Set(x => x.Status, snapshot.Status.ToString())
            .Set(x => x.SellerId, snapshot.SellerId.ToString("D"))
            .Set(x => x.GameId, snapshot.GameId.ToString("D"))
            .Set(x => x.GameCode, snapshot.GameCode)
            .Set(x => x.GameName, snapshot.GameName)
            .Set(x => x.ItemId, snapshot.ItemId.ToString("D"))
            .Set(x => x.TemplateId, snapshot.TemplateId.ToString("D"))
            .Set(x => x.ExternalItemCode, snapshot.ExternalItemCode)
            .Set(x => x.ItemName, snapshot.ItemName)
            .Set(x => x.ItemMetadataJson, snapshot.ItemMetadataJson)
            .Set(x => x.Quantity, snapshot.Quantity)
            .Set(x => x.ListingType, snapshot.ListingType.ToString())
            .Set(x => x.UnitPrice, snapshot.UnitPrice)
            .Set(x => x.GrossGem, snapshot.GrossGem)
            .Set(x => x.StartingPrice, snapshot.StartingPrice)
            .Set(x => x.MinBidIncrement, snapshot.MinBidIncrement)
            .Set(x => x.CurrentHighestBid, snapshot.CurrentHighestBid)
            .Set(x => x.HighestBidderId, snapshot.HighestBidderId?.ToString("D"))
            .Set(x => x.BidCount, snapshot.BidCount)
            .Set(x => x.EffectivePrice, effectivePrice)
            .Set(x => x.EndsAt, snapshot.EndsAt?.UtcDateTime)
            .Set(x => x.CreatedAt, snapshot.CreatedAt.UtcDateTime)
            .Set(x => x.UpdatedAt, snapshot.UpdatedAt.UtcDateTime);

        try
        {
            var result = await _collection.UpdateOneAsync(
                filter,
                update,
                new UpdateOptions { IsUpsert = true },
                ct
            );

            return result.ModifiedCount > 0 || result.UpsertedId is not null;
        }
        catch (MongoWriteException ex) when (ex.WriteError?.Category == ServerErrorCategory.DuplicateKey)
        {
            _logger.LogDebug(
                "Ignored stale or post-tombstone projection event for listing {ListingId} (version {Version}, status {Status}).",
                snapshot.ListingId,
                snapshot.Version,
                snapshot.Status
            );
            return false;
        }
    }

    public async Task<ListingPageDto> SearchActiveAsync(CatalogSearchQuery query, CancellationToken ct)
    {
        var fb = Builders<CatalogListingDocument>.Filter;
        var filters = new List<FilterDefinition<CatalogListingDocument>>
        {
            fb.Eq(x => x.Status, nameof(ListingStatus.Active))
        };

        if (!string.IsNullOrEmpty(query.Query))
        {
            var escaped = Regex.Escape(query.Query);
            filters.Add(fb.Regex(x => x.ItemName, new BsonRegularExpression(escaped, "i")));
        }

        if (query.GameId.HasValue)
            filters.Add(fb.Eq(x => x.GameId, query.GameId.Value.ToString("D")));

        if (query.ListingType.HasValue)
            filters.Add(fb.Eq(x => x.ListingType, query.ListingType.Value.ToString()));

        if (query.MinPrice.HasValue)
            filters.Add(fb.Gte(x => x.EffectivePrice, query.MinPrice.Value));

        if (query.MaxPrice.HasValue)
            filters.Add(fb.Lte(x => x.EffectivePrice, query.MaxPrice.Value));

        var combinedFilter = fb.And(filters);

        var sb = Builders<CatalogListingDocument>.Sort;
        var sortDef = query.Sort switch
        {
            "priceAsc" => sb.Ascending(x => x.EffectivePrice).Ascending(x => x.Id),
            "priceDesc" => sb.Descending(x => x.EffectivePrice).Descending(x => x.Id),
            "endingSoon" => sb.Ascending(x => x.EndsAt).Ascending(x => x.Id),
            _ => sb.Descending(x => x.CreatedAt).Descending(x => x.Id)
        };

        var totalCount = await _collection.CountDocumentsAsync(combinedFilter, cancellationToken: ct);

        var docs = await _collection
            .Find(combinedFilter)
            .Sort(sortDef)
            .Skip((query.Page - 1) * query.PageSize)
            .Limit(query.PageSize)
            .ToListAsync(ct);

        var items = docs.Select(d => d.ToDto()).ToList();
        return new ListingPageDto(items, query.Page, query.PageSize, totalCount);
    }
}