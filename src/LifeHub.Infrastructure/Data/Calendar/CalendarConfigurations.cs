using LifeHub.Core.Calendar;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LifeHub.Infrastructure.Data.Calendar;

// Tables are prefixed "cal_". Linked events are a copy of what the linked calendars hold, rebuilt on every read.

internal sealed class LinkedCalendarConfiguration : IEntityTypeConfiguration<LinkedCalendar>
{
    public void Configure(EntityTypeBuilder<LinkedCalendar> b)
    {
        b.ToTable("cal_linked_calendars");
        b.Property(x => x.Name).HasMaxLength(LinkedCalendarRules.MaxNameLength);
        b.Property(x => x.ProtectedUrl).HasMaxLength(4000);
        b.Property(x => x.Host).HasMaxLength(255);
        b.Property(x => x.Problem).HasMaxLength(500);
        b.HasMany(x => x.Events).WithOne(x => x.Calendar).HasForeignKey(x => x.CalendarId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class LinkedEventConfiguration : IEntityTypeConfiguration<LinkedEvent>
{
    public void Configure(EntityTypeBuilder<LinkedEvent> b)
    {
        b.ToTable("cal_linked_events");
        b.Property(x => x.Uid).HasMaxLength(600);
        b.Property(x => x.Title).HasMaxLength(300);
        b.HasIndex(x => new { x.StartDate, x.EndDate });
        b.HasIndex(x => x.CalendarId);
    }
}
