namespace StorePortal.D365;

public sealed class SessionInfo
{
    public string Token { get; set; } = "";
    public string ExpiresAt { get; set; } = "";
    public string UserId { get; set; } = "";
    public string Name { get; set; } = "";
    public bool MustChangePassword { get; set; }
    public string Company { get; set; } = "";
    public bool ManagerReports { get; set; }
    public List<WarehouseInfo> Warehouses { get; set; } = new();
}

public sealed class WarehouseInfo
{
    public string WarehouseId { get; set; } = "";
    public string Name { get; set; } = "";
    public string StoreCode { get; set; } = "";
    public bool Assigned { get; set; }

    public string Display => string.IsNullOrWhiteSpace(Name) ? WarehouseId : $"{WarehouseId} - {Name.Trim()}";
}

public class TransferSummary
{
    public string TransferId { get; set; } = "";
    public string FromWarehouseId { get; set; } = "";
    public string FromName { get; set; } = "";
    public string ToWarehouseId { get; set; } = "";
    public string ToName { get; set; } = "";
    public string Status { get; set; } = "";
    public string Direction { get; set; } = "";
    public string ShipDate { get; set; } = "";
    public string ReceiveDate { get; set; } = "";
    public string CreatedAt { get; set; } = "";
    public string CreatedBy { get; set; } = "";
    public string ShippedBy { get; set; } = "";
    public string ReceivedBy { get; set; } = "";
    public int LineCount { get; set; }
    public decimal Qty { get; set; }
    public decimal QtyShipped { get; set; }
    public decimal QtyReceived { get; set; }
    public decimal QtyInTransit { get; set; }
    public decimal QtyRemainShip { get; set; }
    public bool HasOpenIssues { get; set; }
    public bool CanShip { get; set; }
    public bool CanReceive { get; set; }
}

public sealed class TransferDetail : TransferSummary
{
    public string TransitWarehouseId { get; set; } = "";
    public List<TransferLine> Lines { get; set; } = new();
    public List<TransferIssue> Issues { get; set; } = new();
}

public sealed class TransferLine
{
    public decimal LineNum { get; set; }
    public string ItemId { get; set; } = "";
    public string ItemName { get; set; } = "";
    public string Unit { get; set; } = "";
    public bool SerialTracked { get; set; }
    public decimal Qty { get; set; }
    public decimal QtyShipped { get; set; }
    public decimal QtyReceived { get; set; }
    public decimal QtyInTransit { get; set; }
    public decimal QtyRemainShip { get; set; }
    public List<string> ShippedSerials { get; set; } = new();
    public List<string> InTransitSerials { get; set; } = new();
    public List<string> ReceivedSerials { get; set; } = new();

    public int Line => (int)LineNum;
}

public sealed class TransferIssue
{
    public decimal LineNum { get; set; }
    public string ItemId { get; set; } = "";
    public string Serial { get; set; } = "";
    public decimal Qty { get; set; }
    public string Status { get; set; } = "";
    public string Note { get; set; } = "";
    public string ReportedBy { get; set; } = "";
    public string ReportedAt { get; set; } = "";
    public string ResolvedBy { get; set; } = "";
    public string ResolvedAt { get; set; } = "";
}

public sealed class TransferResult
{
    public string TransferId { get; set; } = "";
    public string Status { get; set; } = "";
    public decimal Received { get; set; }
    public decimal Missing { get; set; }
}

public sealed class StockRow
{
    public string ItemId { get; set; } = "";
    public string ItemName { get; set; } = "";
    public string Unit { get; set; } = "";
    public bool SerialTracked { get; set; }
    public decimal OnHand { get; set; }
    public decimal Available { get; set; }
    public decimal Reserved { get; set; }
}

public sealed class SerialRow
{
    public string Serial { get; set; } = "";
    public decimal OnHand { get; set; }
    public decimal Available { get; set; }
    public string State { get; set; } = "";
}

/// <summary>A line of a new transfer order.</summary>
public sealed class NewTransferLine
{
    public string ItemId { get; set; } = "";
    public decimal Qty { get; set; }
    public List<string> Serials { get; set; } = new();
}

/// <summary>Serial numbers or a quantity received on one line.</summary>
public sealed class ReceiveLine
{
    public int LineNum { get; set; }
    public decimal? Qty { get; set; }
    public List<string>? Serials { get; set; }
}
