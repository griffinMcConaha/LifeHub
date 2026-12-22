using LifeHub.Core.Insights;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LifeHub.Infrastructure.Data.Insights;

// Tables are prefixed "in_". Enums are stored as text.

internal sealed class ReminderConfiguration : IEntityTypeConfiguration<Reminder>
{
    public void Configure(EntityTypeBuilder<Reminder> b)
    {
        b.ToTable("in_reminders");
        b.Property(x => x.Title).HasMaxLength(300);
        b.Property(x => x.Notes).HasMaxLength(4000);
        b.Property(x => x.Link).HasMaxLength(1000);
        b.Property(x => x.Repeat).HasConversion<string>().HasMaxLength(20);
        b.Ignore(x => x.IsOpen);
        b.HasIndex(x => new { x.DoneAt, x.Date });
    }
}

internal sealed class DismissedInsightConfiguration : IEntityTypeConfiguration<DismissedInsight>
{
    public void Configure(EntityTypeBuilder<DismissedInsight> b)
    {
        b.ToTable("in_dismissed");
        b.HasKey(x => x.Key);
        b.Property(x => x.Key).HasMaxLength(200);
    }
}

internal sealed class RoundupItemConfiguration : IEntityTypeConfiguration<RoundupItem>
{
    public void Configure(EntityTypeBuilder<RoundupItem> b)
    {
        b.ToTable("in_roundup_items");
        b.Property(x => x.Hobby).HasMaxLength(40).IsRequired();
        b.Property(x => x.Feed).HasMaxLength(500).IsRequired();
        b.Property(x => x.Title).HasMaxLength(HobbyRoundup.MaxTitle + 1).IsRequired();
        b.Property(x => x.Url).HasMaxLength(1000).IsRequired();
        b.Property(x => x.Summary).HasMaxLength(HobbyRoundup.MaxSummary + 1);
        b.HasIndex(x => x.Url).IsUnique();
        b.HasIndex(x => x.FetchedAt);
    }
}
