namespace Hlibz.Results.Tests;

/// <summary>
/// An error set.
/// </summary>
public union PayOrderError(OrderNotFound, OrderClosed);

/// <summary>
/// A smaller error set, which <see cref="PayOrderError"/> lists all of.
/// </summary>
public union FindOrderError(OrderNotFound);
