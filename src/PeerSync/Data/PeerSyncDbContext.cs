using Microsoft.EntityFrameworkCore;
using PeerSync.Data.Entities;

namespace PeerSync.Data;

// Контекст базы данных PeerSync
// Схема создается миграциями EF Core, начальные данные - SQL-скриптами
public class PeerSyncDbContext : DbContext
{
    // настройки подключения и конфигурацию Entity Framework
    public PeerSyncDbContext(DbContextOptions<PeerSyncDbContext> options) : base(options) { }

    // Таблицы базы данных, доступные через EF Core.
    public DbSet<User> Users => Set<User>();
    public DbSet<Profile> Profiles => Set<Profile>();
    public DbSet<StudyGroup> StudyGroups => Set<StudyGroup>();
    public DbSet<Subject> Subjects => Set<Subject>();
    public DbSet<Goal> Goals => Set<Goal>();
    public DbSet<UserSubject> UserSubjects => Set<UserSubject>();
    public DbSet<UserGoal> UserGoals => Set<UserGoal>();
    public DbSet<Slot> Availability => Set<Slot>();
    public DbSet<MatchRequest> MatchRequests => Set<MatchRequest>();
    public DbSet<Message> Messages => Set<Message>();

    // Настраивает таблицы, столбцы, ограничения, индексы и связи между сущностями
    protected override void OnModelCreating(ModelBuilder b)
    {
        // Настройка таблицы пользователей.
        b.Entity<User>(e =>
        {
            e.ToTable("Users");
            e.Property(x => x.Email).HasMaxLength(256).IsRequired();
            e.HasIndex(x => x.Email).IsUnique(); 
            e.Property(x => x.PasswordHash).HasMaxLength(32).IsRequired();
            e.Property(x => x.PasswordSalt).HasMaxLength(16).IsRequired();
            e.Property(x => x.CreatedAtUtc).HasColumnType("datetime2(0)").HasDefaultValueSql("SYSUTCDATETIME()");
            e.Property(x => x.FullName).HasMaxLength(100).IsRequired();
            e.Property(x => x.Role).HasConversion<byte>().HasDefaultValue(UserRole.Student);
            e.Property(x => x.IsBlocked).HasDefaultValue(false);
        });

        // Настройка учебных групп
        b.Entity<StudyGroup>(e =>
        {
            e.ToTable("StudyGroups");
            e.Property(x => x.Name).HasMaxLength(50).IsRequired();
            e.HasIndex(x => x.Name).IsUnique(); 
        });

        // Настройка анкет пользователей
        b.Entity<Profile>(e =>
        {
            e.ToTable("Profiles");
            e.Property(x => x.Nickname).HasMaxLength(50).IsRequired();
            e.Property(x => x.TimeZoneId).HasMaxLength(100).IsRequired();
            e.Property(x => x.UpdatedAtUtc).HasColumnType("datetime2(0)").HasDefaultValueSql("SYSUTCDATETIME()");
            e.HasIndex(x => x.UserId).IsUnique(); 
            e.HasOne(x => x.User).WithOne(u => u.Profile)
                .HasForeignKey<Profile>(x => x.UserId).OnDelete(DeleteBehavior.Restrict); 
            e.HasOne(x => x.Group).WithMany()
                .HasForeignKey(x => x.GroupId).OnDelete(DeleteBehavior.Restrict);
        });

        // Настройка справочника предметов
        b.Entity<Subject>(e =>
        {
            e.ToTable("Subjects");
            e.Property(x => x.Name).HasMaxLength(100).IsRequired();
            e.HasIndex(x => x.Name).IsUnique();
        });

        // Настройка справочника целей обучения
        b.Entity<Goal>(e =>
        {
            e.ToTable("Goals");
            e.Property(x => x.Name).HasMaxLength(100).IsRequired();
            e.HasIndex(x => x.Name).IsUnique();
        });

        // Связующая таблица между анкетами и предметами
        b.Entity<UserSubject>(e =>
        {
            e.ToTable("UserSubjects");
            e.HasKey(x => new { x.ProfileId, x.SubjectId }); 
            e.HasOne(x => x.Profile).WithMany(p => p.Subjects)
                .HasForeignKey(x => x.ProfileId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Subject).WithMany()
                .HasForeignKey(x => x.SubjectId).OnDelete(DeleteBehavior.Restrict);
        });

        // Связующая таблица между анкетами и целями 
        b.Entity<UserGoal>(e =>
        {
            e.ToTable("UserGoals");
            e.HasKey(x => new { x.ProfileId, x.GoalId });
            e.HasOne(x => x.Profile).WithMany(p => p.Goals)
                .HasForeignKey(x => x.ProfileId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Goal).WithMany()
                .HasForeignKey(x => x.GoalId).OnDelete(DeleteBehavior.Restrict);
        });

        // Настройка таблицы доступного времени пользователей
        b.Entity<Slot>(e =>
        {
            e.ToTable("Availability");
            e.HasIndex(x => x.ProfileId); // Индекс ускоряет поиск слотов по анкете.
            e.HasOne(x => x.Profile).WithMany(p => p.Slots)
                .HasForeignKey(x => x.ProfileId).OnDelete(DeleteBehavior.Cascade);
        });

        // Настройка запросов на создание пары
        b.Entity<MatchRequest>(e =>
        {
            e.ToTable("MatchRequests");
            e.Property(x => x.Status).HasConversion<byte>().HasDefaultValue(RequestStatus.Pending);
            e.Property(x => x.IsCompleted).HasDefaultValue(false);
            e.Property(x => x.CreatedAtUtc).HasColumnType("datetime2(0)").HasDefaultValueSql("SYSUTCDATETIME()");
            e.HasOne(x => x.FromUser).WithMany()
                .HasForeignKey(x => x.FromUserId).OnDelete(DeleteBehavior.Restrict); 
            e.HasOne(x => x.ToUser).WithMany()
                .HasForeignKey(x => x.ToUserId).OnDelete(DeleteBehavior.Restrict); 
        });

        // Настройка сообщений в переписке
        b.Entity<Message>(e =>
        {
            e.ToTable("Messages");
            e.Property(x => x.Body).HasMaxLength(1000).IsRequired();
            e.Property(x => x.SentAtUtc).HasColumnType("datetime2(0)").HasDefaultValueSql("SYSUTCDATETIME()");
            e.HasOne(x => x.MatchRequest).WithMany()
                .HasForeignKey(x => x.MatchRequestId).OnDelete(DeleteBehavior.Restrict); 
            e.HasOne(x => x.Sender).WithMany()
                .HasForeignKey(x => x.SenderUserId).OnDelete(DeleteBehavior.Restrict); 
        });
    }
}