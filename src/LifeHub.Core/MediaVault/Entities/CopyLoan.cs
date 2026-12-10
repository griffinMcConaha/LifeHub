namespace LifeHub.Core.MediaVault.Entities;

/// <summary>A copy lent to someone (decision 049). Out until <see cref="ReturnedOn"/> is set; kept afterwards as history.</summary>
public class CopyLoan
{
    public int Id { get; set; }
    public int CopyId { get; set; }
    public Copy? Copy { get; set; }
    /// <summary>Who has it, as written: "Dana" or "Dana Lee". Matched to People by full or first name.</summary>
    public string Borrower { get; set; } = "";
    public DateOnly LentOn { get; set; }
    /// <summary>When to ask for it back. Null: no reminder.</summary>
    public DateOnly? DueBack { get; set; }
    public DateOnly? ReturnedOn { get; set; }
    public string? Notes { get; set; }
    public DateTime CreatedAt { get; set; }

    public bool IsOut => ReturnedOn is null;
}
