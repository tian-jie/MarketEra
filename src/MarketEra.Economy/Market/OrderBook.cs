namespace MarketEra.Economy.Market;

public sealed class OrderBook
{
    private readonly List<Order> _orders = [];
    private long _nextId = 1;
    private int _arrivalSequence;

    public IReadOnlyList<Order> Orders => _orders;

    public Order AddRestingOrder(string accountId, OrderSide side, string category, string region, long limitPriceFen, int quantity, int tick)
    {
        var order = new Order
        {
            Id = _nextId++,
            AccountId = accountId,
            Side = side,
            Category = category,
            Region = region,
            LimitPriceFen = limitPriceFen,
            RemainingQuantity = quantity,
            ArrivalSequence = ++_arrivalSequence,
            PlacedTick = tick,
        };
        _orders.Add(order);
        return order;
    }

    public void RemoveFilledOrders()
    {
        _orders.RemoveAll(o => o.RemainingQuantity <= 0);
    }

    public IEnumerable<Order> BuysForCategory(string category, string? region = null) =>
        _orders.Where(o => o.Side == OrderSide.Buy && o.Category == category && o.RemainingQuantity > 0
            && (region == null || o.Region == region));

    public IEnumerable<Order> SellsForCategory(string category, string? region = null) =>
        _orders.Where(o => o.Side == OrderSide.Sell && o.Category == category && o.RemainingQuantity > 0
            && (region == null || o.Region == region));

    public IReadOnlyList<Order> RestingOrdersForRegion(string region) =>
        _orders.Where(o => o.Region == region && o.RemainingQuantity > 0).ToList();

    public long NextOrderId => _nextId;

    public int NextArrivalSequence => _arrivalSequence;

    public void Restore(IReadOnlyList<Order> orders, long nextId, int nextArrivalSequence)
    {
        _orders.Clear();
        _orders.AddRange(orders);
        _nextId = nextId;
        _arrivalSequence = nextArrivalSequence;
    }
}