namespace PeerSync.Data.Entities;

// Учeтная запись 
public class User
{
    public int Id { get; set; }
    public string Email { get; set; } = "";
    public byte[] PasswordHash { get; set; } = [];
    public byte[] PasswordSalt { get; set; } = [];
    public DateTime CreatedAtUtc { get; set; }
    public string FullName { get; set; } = "";
    public UserRole Role { get; set; }
    public bool IsBlocked { get; set; }
    // Анкета студента
    public Profile? Profile { get; set; }
}

// Анкета студента
public class Profile
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public string Nickname { get; set; } = "";
    public byte Course { get; set; }
    public string TimeZoneId { get; set; } = "";
    // Смещение от UTC в минутах на момент сохранения профиля
    public short UtcOffsetMin { get; set; }
    public int? GroupId { get; set; }
    public DateTime UpdatedAtUtc { get; set; }

    public User User { get; set; } = null!;
    public StudyGroup? Group { get; set; }
    public List<UserSubject> Subjects { get; set; } = [];
    public List<UserGoal> Goals { get; set; } = [];
    public List<Slot> Slots { get; set; } = [];
}

// Учебная группа
public class StudyGroup
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
}

// Предмет 
public class Subject
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
}

// Цель обучения 
public class Goal
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
}

// Связь анкеты с предметом 
public class UserSubject
{
    public int ProfileId { get; set; }
    public int SubjectId { get; set; }
    public Profile Profile { get; set; } = null!;
    public Subject Subject { get; set; } = null!;
}

// Связь анкеты с целью 
public class UserGoal
{
    public int ProfileId { get; set; }
    public int GoalId { get; set; }
    public Profile Profile { get; set; } = null!;
    public Goal Goal { get; set; } = null!;
}

// Недельный слот доступности в UTC 
public class Slot
{
    public int Id { get; set; }
    public int ProfileId { get; set; }
    public byte DayOfWeek { get; set; }
    public byte StartHourUtc { get; set; }
    public byte EndHourUtc { get; set; }
    public Profile Profile { get; set; } = null!;
}

// Запрос на совместную учeбу
public class MatchRequest
{
    public int Id { get; set; }
    public int FromUserId { get; set; }
    public int ToUserId { get; set; }
    public RequestStatus Status { get; set; }
    public byte MatchPercent { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    // Совместная работа пары выполнена 
    public bool IsCompleted { get; set; }
    public User FromUser { get; set; } = null!;
    public User ToUser { get; set; } = null!;
}

// Сообщение чата 
public class Message
{
    public int Id { get; set; }
    public int MatchRequestId { get; set; }
    public int SenderUserId { get; set; }
    public string Body { get; set; } = "";
    public DateTime SentAtUtc { get; set; }

    public MatchRequest MatchRequest { get; set; } = null!;
    public User Sender { get; set; } = null!;
}
