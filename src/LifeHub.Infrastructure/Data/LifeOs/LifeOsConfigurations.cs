using LifeHub.Core.LifeOs;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LifeHub.Infrastructure.Data.LifeOs;

// Tables are prefixed "lo_". Enums are stored as text. Import keys are indexed so a second
// import can tell what it has already brought across.

internal sealed class LifeTaskConfiguration : IEntityTypeConfiguration<LifeTask>
{
    public void Configure(EntityTypeBuilder<LifeTask> b)
    {
        b.ToTable("lo_tasks");
        b.Property(x => x.Title).HasMaxLength(500);
        b.Property(x => x.Area).HasMaxLength(80);
        b.Property(x => x.State).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Priority).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Notes).HasMaxLength(4000);
        b.Property(x => x.Link).HasMaxLength(1000);
        b.Property(x => x.WaitingOn).HasMaxLength(300);
        b.Property(x => x.HomeRoom).HasMaxLength(80);
        b.Property(x => x.Responsibility).HasMaxLength(80);
        b.Property(x => x.HomeEffort).HasConversion<string>().HasMaxLength(12);
        b.Property(x => x.ImportKey).HasMaxLength(40);
        b.Ignore(x => x.IsOpen);
        b.HasOne(x => x.Project).WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.SetNull);
        b.HasOne(x => x.Goal).WithMany().HasForeignKey(x => x.GoalId).OnDelete(DeleteBehavior.SetNull);
        b.Property(x => x.RepeatUnit).HasConversion<string>().HasMaxLength(10);
        b.Property(x => x.RepeatFrom).HasConversion<string>().HasMaxLength(12);
        b.Ignore(x => x.Repeats);
        b.HasIndex(x => x.State);
        b.HasIndex(x => x.PlannedFor);
        b.HasIndex(x => x.RepeatedFromId);
        b.HasIndex(x => x.ImportKey);
    }
}

internal sealed class ProjectConfiguration : IEntityTypeConfiguration<Project>
{
    public void Configure(EntityTypeBuilder<Project> b)
    {
        b.ToTable("lo_projects");
        b.Property(x => x.Name).HasMaxLength(300);
        b.Property(x => x.Area).HasMaxLength(80);
        b.Property(x => x.State).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Priority).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Outcome).HasMaxLength(2000);
        b.Property(x => x.NextMilestone).HasMaxLength(2000);
        b.Property(x => x.ProjectType).HasMaxLength(80);
        b.Property(x => x.Notes).HasMaxLength(4000);
        b.Property(x => x.ImportKey).HasMaxLength(40);
        b.HasIndex(x => x.ImportKey);
    }
}

internal sealed class ProjectStepConfiguration : IEntityTypeConfiguration<ProjectStep>
{
    public void Configure(EntityTypeBuilder<ProjectStep> b)
    {
        b.ToTable("lo_project_steps");
        b.Property(x => x.Title).HasMaxLength(500);
        b.Property(x => x.Phase).HasMaxLength(80);
        b.Property(x => x.State).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Priority).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Deliverable).HasMaxLength(2000);
        b.Property(x => x.EstimatedHours).HasPrecision(6, 2);
        b.Property(x => x.ImportKey).HasMaxLength(40);
        b.HasOne(x => x.Project).WithMany(p => p.Steps).HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(x => x.ImportKey);
    }
}

internal sealed class GoalConfiguration : IEntityTypeConfiguration<Goal>
{
    public void Configure(EntityTypeBuilder<Goal> b)
    {
        b.ToTable("lo_goals");
        b.Property(x => x.Name).HasMaxLength(300);
        b.Property(x => x.Area).HasMaxLength(80);
        b.Property(x => x.Cadence).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Direction).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Target).HasPrecision(12, 2);
        b.Property(x => x.Unit).HasMaxLength(40);
        b.Property(x => x.FinanceGoal).HasMaxLength(200);
        b.Property(x => x.ImportKey).HasMaxLength(40);
        b.HasOne(x => x.Project).WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.SetNull);
        b.HasIndex(x => x.ImportKey);
    }
}

internal sealed class GoalEntryConfiguration : IEntityTypeConfiguration<GoalEntry>
{
    public void Configure(EntityTypeBuilder<GoalEntry> b)
    {
        b.ToTable("lo_goal_entries");
        b.Property(x => x.Amount).HasPrecision(12, 2);
        b.Property(x => x.Note).HasMaxLength(500);
        b.HasOne(x => x.Goal).WithMany(g => g.Entries).HasForeignKey(x => x.GoalId).OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(x => new { x.GoalId, x.Date });
    }
}

internal sealed class HabitConfiguration : IEntityTypeConfiguration<Habit>
{
    public void Configure(EntityTypeBuilder<Habit> b)
    {
        b.ToTable("lo_habits");
        b.Property(x => x.Name).HasMaxLength(200);
        b.Property(x => x.Area).HasMaxLength(80);
    }
}

internal sealed class HabitLogConfiguration : IEntityTypeConfiguration<HabitLog>
{
    public void Configure(EntityTypeBuilder<HabitLog> b)
    {
        b.ToTable("lo_habit_logs");
        // One mark per habit per day: logging twice is the same as once.
        b.HasKey(x => new { x.HabitId, x.Date });
        b.HasOne(x => x.Habit).WithMany(h => h.Logs).HasForeignKey(x => x.HabitId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class RoutineBlockConfiguration : IEntityTypeConfiguration<RoutineBlock>
{
    public void Configure(EntityTypeBuilder<RoutineBlock> b)
    {
        b.ToTable("lo_routine_blocks");
        b.Property(x => x.Title).HasMaxLength(300);
        b.Property(x => x.Area).HasMaxLength(80);
        b.Property(x => x.Notes).HasMaxLength(2000);
        b.Property(x => x.Kind).HasConversion<string>().HasMaxLength(20);
    }
}

internal sealed class ScheduleBlockConfiguration : IEntityTypeConfiguration<ScheduleBlock>
{
    public void Configure(EntityTypeBuilder<ScheduleBlock> b)
    {
        b.ToTable("lo_schedule_blocks");
        b.Property(x => x.Title).HasMaxLength(300);
        b.Property(x => x.Area).HasMaxLength(80);
        b.Property(x => x.Kind).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Energy).HasConversion<string>().HasMaxLength(10);
        b.Property(x => x.Focus).HasMaxLength(2000);
        b.Property(x => x.ImportKey).HasMaxLength(40);
        b.HasIndex(x => x.StartUtc);
        b.HasIndex(x => x.ImportKey);
    }
}

internal sealed class CheckInConfiguration : IEntityTypeConfiguration<CheckIn>
{
    public void Configure(EntityTypeBuilder<CheckIn> b)
    {
        b.ToTable("lo_check_ins");
        b.Property(x => x.SleepHours).HasPrecision(4, 1);
        b.Property(x => x.Notes).HasMaxLength(2000);
        b.Ignore(x => x.AnyFromHealth);
        b.Property(x => x.ImportKey).HasMaxLength(40);
        b.HasIndex(x => x.Date).IsUnique();
        b.HasIndex(x => x.ImportKey);
    }
}

internal sealed class WeeklyReviewConfiguration : IEntityTypeConfiguration<WeeklyReview>
{
    public void Configure(EntityTypeBuilder<WeeklyReview> b)
    {
        b.ToTable("lo_weekly_reviews");
        b.Property(x => x.Priority1).HasMaxLength(300);
        b.Property(x => x.Priority2).HasMaxLength(300);
        b.Property(x => x.Priority3).HasMaxLength(300);
        b.Property(x => x.Notes).HasMaxLength(4000);
        b.HasIndex(x => x.WeekOf).IsUnique();
    }
}

internal sealed class ConnectionConfiguration : IEntityTypeConfiguration<Connection>
{
    public void Configure(EntityTypeBuilder<Connection> b)
    {
        b.ToTable("lo_connections");
        b.Property(x => x.Name).HasMaxLength(200).IsRequired();
        b.Property(x => x.Context).HasMaxLength(300);
        b.Property(x => x.Notes).HasMaxLength(4000);
    }
}

internal sealed class DecisionEntryConfiguration : IEntityTypeConfiguration<DecisionEntry>
{
    public void Configure(EntityTypeBuilder<DecisionEntry> b)
    {
        b.ToTable("lo_decisions");
        b.Property(x => x.Title).HasMaxLength(300).IsRequired();
        b.Property(x => x.Why).HasMaxLength(4000);
        b.Property(x => x.Expected).HasMaxLength(2000);
        b.Property(x => x.Outcome).HasMaxLength(4000);
        b.Property(x => x.Verdict).HasConversion<string>().HasMaxLength(10);
        b.HasIndex(x => x.ReviewOn);
        b.Property(x => x.ImportKey).HasMaxLength(40);
        b.HasIndex(x => x.ImportKey);
    }
}

internal sealed class WorkWinConfiguration : IEntityTypeConfiguration<WorkWin>
{
    public void Configure(EntityTypeBuilder<WorkWin> b)
    {
        b.ToTable("lo_work_wins");
        b.Property(x => x.Title).HasMaxLength(500).IsRequired();
        b.Property(x => x.Impact).HasMaxLength(2000);
        b.Property(x => x.Tag).HasMaxLength(100);
        b.HasIndex(x => x.Date);
    }
}

internal sealed class StudyCardConfiguration : IEntityTypeConfiguration<StudyCard>
{
    public void Configure(EntityTypeBuilder<StudyCard> b)
    {
        b.ToTable("lo_study_cards");
        b.Property(x => x.Deck).HasMaxLength(100).IsRequired();
        b.Property(x => x.Front).HasMaxLength(2000).IsRequired();
        b.Property(x => x.Back).HasMaxLength(4000).IsRequired();
        b.HasIndex(x => new { x.Deck, x.DueOn });
    }
}

// Learning (decision 062).

internal sealed class LearningTopicConfiguration : IEntityTypeConfiguration<LearningTopic>
{
    public void Configure(EntityTypeBuilder<LearningTopic> b)
    {
        b.ToTable("lo_learning_topics");
        b.Property(x => x.Title).HasMaxLength(300).IsRequired();
        b.Property(x => x.Area).HasMaxLength(100);
        b.Property(x => x.Notes).HasMaxLength(4000);
    }
}

internal sealed class DailySkillConfiguration : IEntityTypeConfiguration<DailySkill>
{
    public void Configure(EntityTypeBuilder<DailySkill> b)
    {
        b.ToTable("lo_daily_skills");
        b.Property(x => x.SkillKey).HasMaxLength(80);
        b.Property(x => x.Title).HasMaxLength(300).IsRequired();
        b.Property(x => x.Area).HasMaxLength(100);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Explanation).HasMaxLength(4000);
        b.HasIndex(x => x.Date);
    }
}

internal sealed class LearningSessionConfiguration : IEntityTypeConfiguration<LearningSession>
{
    public void Configure(EntityTypeBuilder<LearningSession> b)
    {
        b.ToTable("lo_learning_sessions");
        b.Property(x => x.Kind).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Topic).HasMaxLength(300).IsRequired();
        b.Property(x => x.Area).HasMaxLength(100);
        b.Property(x => x.Note).HasMaxLength(4000);
        b.Property(x => x.SkillKey).HasMaxLength(80);
        b.HasIndex(x => x.Date);
    }
}

internal sealed class HomeStorageConfiguration : IEntityTypeConfiguration<HomeStorage>
{
    public void Configure(EntityTypeBuilder<HomeStorage> b)
    {
        b.ToTable("lo_home_storage");
        b.Property(x => x.Item).HasMaxLength(140).IsRequired();
        b.Property(x => x.Room).HasMaxLength(80).IsRequired();
        b.Property(x => x.Spot).HasMaxLength(200).IsRequired();
        b.Property(x => x.Notes).HasMaxLength(2000);
        b.HasIndex(x => x.Room);
    }
}
