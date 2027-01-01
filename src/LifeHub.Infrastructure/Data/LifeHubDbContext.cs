using LifeHub.Core.Calendar;
using LifeHub.Core.Cavs;
using LifeHub.Core.Closet;
using LifeHub.Core.Insights;
using LifeHub.Core.LifeOs;
using LifeHub.Core.MediaVault.Entities;
using LifeHub.Core.Platform;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace LifeHub.Infrastructure.Data;

/// <summary>
/// The one database for every module. Provider-specific subclasses
/// (<see cref="SqliteLifeHubDbContext"/>, <see cref="PostgresLifeHubDbContext"/>) exist only so
/// each provider keeps its own migration history; application code depends on this type.
/// </summary>
public abstract class LifeHubDbContext : IdentityDbContext<IdentityUser>
{
    protected LifeHubDbContext(DbContextOptions options) : base(options)
    {
    }

    // Platform
    public DbSet<BackupRun> BackupRuns => Set<BackupRun>();
    public DbSet<ApiToken> ApiTokens => Set<ApiToken>();
    public DbSet<AppSetting> AppSettings => Set<AppSetting>();

    // MediaVault
    public DbSet<Artist> Artists => Set<Artist>();
    public DbSet<Release> Releases => Set<Release>();
    public DbSet<ReleaseArtist> ReleaseArtists => Set<ReleaseArtist>();
    public DbSet<Genre> Genres => Set<Genre>();
    public DbSet<ReleaseGenre> ReleaseGenres => Set<ReleaseGenre>();
    public DbSet<ReleaseIdentifier> ReleaseIdentifiers => Set<ReleaseIdentifier>();
    public DbSet<Medium> Media => Set<Medium>();
    public DbSet<Track> Tracks => Set<Track>();
    public DbSet<Copy> Copies => Set<Copy>();
    public DbSet<CopyRunoutReading> CopyRunoutReadings => Set<CopyRunoutReading>();
    public DbSet<CopyLoan> CopyLoans => Set<CopyLoan>();
    public DbSet<PriceSnapshot> PriceSnapshots => Set<PriceSnapshot>();
    public DbSet<WishlistEntry> WishlistEntries => Set<WishlistEntry>();
    public DbSet<PriceWatch> PriceWatches => Set<PriceWatch>();
    public DbSet<Play> Plays => Set<Play>();
    public DbSet<FavoriteTrack> FavoriteTracks => Set<FavoriteTrack>();
    public DbSet<MatchQueueEntry> MatchQueue => Set<MatchQueueEntry>();
    public DbSet<ShelfSession> ShelfSessions => Set<ShelfSession>();
    public DbSet<StreamedTrack> StreamedTracks => Set<StreamedTrack>();
    public DbSet<GamePlaytime> GamePlaytimes => Set<GamePlaytime>();
    public DbSet<SpotifyTopItem> SpotifyTopItems => Set<SpotifyTopItem>();
    public DbSet<SpotifySavedAlbum> SpotifySavedAlbums => Set<SpotifySavedAlbum>();
    public DbSet<CollectionTag> CollectionTags => Set<CollectionTag>();

    // LifeOS
    public DbSet<HomeStorage> HomeStorage => Set<HomeStorage>();
    public DbSet<LifeTask> LifeTasks => Set<LifeTask>();
    public DbSet<Project> Projects => Set<Project>();
    public DbSet<ProjectStep> ProjectSteps => Set<ProjectStep>();
    public DbSet<Goal> Goals => Set<Goal>();
    public DbSet<GoalEntry> GoalEntries => Set<GoalEntry>();
    public DbSet<Habit> Habits => Set<Habit>();
    public DbSet<HabitLog> HabitLogs => Set<HabitLog>();
    public DbSet<ScheduleBlock> ScheduleBlocks => Set<ScheduleBlock>();
    public DbSet<RoutineBlock> RoutineBlocks => Set<RoutineBlock>();
    public DbSet<CheckIn> CheckIns => Set<CheckIn>();
    public DbSet<WeeklyReview> WeeklyReviews => Set<WeeklyReview>();
    public DbSet<Connection> Connections => Set<Connection>();
    public DbSet<DecisionEntry> Decisions => Set<DecisionEntry>();
    public DbSet<WorkWin> WorkWins => Set<WorkWin>();
    public DbSet<StudyCard> StudyCards => Set<StudyCard>();
    public DbSet<LearningTopic> LearningTopics => Set<LearningTopic>();
    public DbSet<DailySkill> DailySkills => Set<DailySkill>();
    public DbSet<LearningSession> LearningSessions => Set<LearningSession>();

    // Insights
    public DbSet<Reminder> Reminders => Set<Reminder>();
    public DbSet<DismissedInsight> DismissedInsights => Set<DismissedInsight>();
    public DbSet<RoundupItem> RoundupItems => Set<RoundupItem>();

    // Calendar (decision 085)
    public DbSet<LinkedCalendar> LinkedCalendars => Set<LinkedCalendar>();
    public DbSet<LinkedEvent> LinkedEvents => Set<LinkedEvent>();

    // Cavs
    public DbSet<CavsGame> CavsGames => Set<CavsGame>();
    public DbSet<CavsEvent> CavsEvents => Set<CavsEvent>();

    // Closet
    public DbSet<ClothingItem> ClothingItems => Set<ClothingItem>();
    public DbSet<ClothingWear> ClothingWears => Set<ClothingWear>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        // Each module keeps its EF configuration next to it (Data/MediaVault, later Data/Finance…).
        builder.ApplyConfigurationsFromAssembly(typeof(LifeHubDbContext).Assembly);
    }
}

public sealed class SqliteLifeHubDbContext(DbContextOptions<SqliteLifeHubDbContext> options) : LifeHubDbContext(options);

public sealed class PostgresLifeHubDbContext(DbContextOptions<PostgresLifeHubDbContext> options) : LifeHubDbContext(options);
