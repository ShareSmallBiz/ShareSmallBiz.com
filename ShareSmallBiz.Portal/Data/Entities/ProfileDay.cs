namespace ShareSmallBiz.Portal.Data.Entities;

/// <summary>How often a member's listing was used on one day. Only totals: nothing about who the visitors were.</summary>
public class ProfileDay
{
    public required string UserId { get; set; }
    /// <summary>The day in Wichita.</summary>
    public DateOnly Day { get; set; }
    public int Views { get; set; }
    public int Calls { get; set; }
    public int Website { get; set; }
    public int Social { get; set; }
}
