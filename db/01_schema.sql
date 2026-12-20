/* PeerSync - создание базы данных */
USE master;
GO
IF DB_ID(N'PeerSync') IS NULL
    CREATE DATABASE PeerSync COLLATE Cyrillic_General_CI_AS;
GO
USE PeerSync;
GO

/* ---------- Users ---------- */
IF OBJECT_ID(N'dbo.Users') IS NULL
CREATE TABLE dbo.Users (
    Id            INT IDENTITY(1,1) NOT NULL,
    Email         NVARCHAR(256)     NOT NULL,
    PasswordHash  VARBINARY(32)     NOT NULL,   -- PBKDF2-HMAC-SHA256, 32 байта
    PasswordSalt  VARBINARY(16)     NOT NULL,   -- соль 16 байт
    CreatedAtUtc  DATETIME2(0)      NOT NULL CONSTRAINT DF_Users_CreatedAtUtc DEFAULT SYSUTCDATETIME(),
    CONSTRAINT PK_Users PRIMARY KEY (Id),
    CONSTRAINT UQ_Users_Email UNIQUE (Email)
);
GO

/* ---------- Profiles ---------- */
IF OBJECT_ID(N'dbo.Profiles') IS NULL
CREATE TABLE dbo.Profiles (
    Id            INT IDENTITY(1,1) NOT NULL,
    UserId        INT               NOT NULL,
    Nickname      NVARCHAR(50)      NOT NULL,
    Course        TINYINT           NOT NULL,
    TimeZoneId    NVARCHAR(100)     NOT NULL,   -- идентификатор TimeZoneInfo
    UtcOffsetMin  SMALLINT          NOT NULL,   -- смещение от UTC в минутах
    CONSTRAINT PK_Profiles PRIMARY KEY (Id),
    CONSTRAINT UQ_Profiles_UserId UNIQUE (UserId),
    CONSTRAINT FK_Profiles_Users FOREIGN KEY (UserId) REFERENCES dbo.Users(Id),
    CONSTRAINT CK_Profiles_Course CHECK (Course BETWEEN 1 AND 6),
    CONSTRAINT CK_Profiles_UtcOffsetMin CHECK (UtcOffsetMin BETWEEN -840 AND 840)
);
GO

/* ---------- Справочники ---------- */
IF OBJECT_ID(N'dbo.Subjects') IS NULL
CREATE TABLE dbo.Subjects (
    Id    INT IDENTITY(1,1) NOT NULL,
    Name  NVARCHAR(100)     NOT NULL,
    CONSTRAINT PK_Subjects PRIMARY KEY (Id),
    CONSTRAINT UQ_Subjects_Name UNIQUE (Name)
);
GO
IF OBJECT_ID(N'dbo.Goals') IS NULL
CREATE TABLE dbo.Goals (
    Id    INT IDENTITY(1,1) NOT NULL,
    Name  NVARCHAR(100)     NOT NULL,
    CONSTRAINT PK_Goals PRIMARY KEY (Id),
    CONSTRAINT UQ_Goals_Name UNIQUE (Name)
);
GO

/* ---------- Связи «многие ко многим» ---------- */
IF OBJECT_ID(N'dbo.UserSubjects') IS NULL
CREATE TABLE dbo.UserSubjects (
    ProfileId  INT NOT NULL,
    SubjectId  INT NOT NULL,
    CONSTRAINT PK_UserSubjects PRIMARY KEY (ProfileId, SubjectId),
    CONSTRAINT FK_UserSubjects_Profiles FOREIGN KEY (ProfileId) REFERENCES dbo.Profiles(Id) ON DELETE CASCADE,
    CONSTRAINT FK_UserSubjects_Subjects FOREIGN KEY (SubjectId) REFERENCES dbo.Subjects(Id)
);
GO
IF OBJECT_ID(N'dbo.UserGoals') IS NULL
CREATE TABLE dbo.UserGoals (
    ProfileId  INT NOT NULL,
    GoalId     INT NOT NULL,
    CONSTRAINT PK_UserGoals PRIMARY KEY (ProfileId, GoalId),
    CONSTRAINT FK_UserGoals_Profiles FOREIGN KEY (ProfileId) REFERENCES dbo.Profiles(Id) ON DELETE CASCADE,
    CONSTRAINT FK_UserGoals_Goals FOREIGN KEY (GoalId) REFERENCES dbo.Goals(Id)
);
GO

/* ---------- Availability: недельные слоты в UTC ---------- */
IF OBJECT_ID(N'dbo.Availability') IS NULL
CREATE TABLE dbo.Availability (
    Id           INT IDENTITY(1,1) NOT NULL,
    ProfileId    INT               NOT NULL,
    DayOfWeek    TINYINT           NOT NULL,    -- 0 = воскресенье ... 6 = суббота (как System.DayOfWeek)
    StartHourUtc TINYINT           NOT NULL,
    EndHourUtc   TINYINT           NOT NULL,
    CONSTRAINT PK_Availability PRIMARY KEY (Id),
    CONSTRAINT FK_Availability_Profiles FOREIGN KEY (ProfileId) REFERENCES dbo.Profiles(Id) ON DELETE CASCADE,
    CONSTRAINT CK_Availability_Day   CHECK (DayOfWeek BETWEEN 0 AND 6),
    CONSTRAINT CK_Availability_Start CHECK (StartHourUtc BETWEEN 0 AND 23),
    CONSTRAINT CK_Availability_End   CHECK (EndHourUtc BETWEEN 1 AND 24),
    CONSTRAINT CK_Availability_Range CHECK (StartHourUtc < EndHourUtc)
);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Availability_ProfileId')
    CREATE INDEX IX_Availability_ProfileId ON dbo.Availability(ProfileId);
GO

/* ---------- MatchRequests ---------- */
-- Status: 0 = Ожидает, 1 = Принят, 2 = Отклонён
IF OBJECT_ID(N'dbo.MatchRequests') IS NULL
CREATE TABLE dbo.MatchRequests (
    Id            INT IDENTITY(1,1) NOT NULL,
    FromUserId    INT               NOT NULL,
    ToUserId      INT               NOT NULL,
    Status        TINYINT           NOT NULL CONSTRAINT DF_MatchRequests_Status DEFAULT 0,
    MatchPercent  TINYINT           NOT NULL,
    CreatedAtUtc  DATETIME2(0)      NOT NULL CONSTRAINT DF_MatchRequests_CreatedAtUtc DEFAULT SYSUTCDATETIME(),
    CONSTRAINT PK_MatchRequests PRIMARY KEY (Id),
    CONSTRAINT FK_MatchRequests_From FOREIGN KEY (FromUserId) REFERENCES dbo.Users(Id),   -- NO ACTION (Restrict)
    CONSTRAINT FK_MatchRequests_To   FOREIGN KEY (ToUserId)   REFERENCES dbo.Users(Id),   -- NO ACTION (Restrict)
    CONSTRAINT CK_MatchRequests_Status  CHECK (Status IN (0, 1, 2)),
    CONSTRAINT CK_MatchRequests_Percent CHECK (MatchPercent BETWEEN 0 AND 100),
    CONSTRAINT CK_MatchRequests_NotSelf CHECK (FromUserId <> ToUserId)
);
GO
-- один активный («Ожидает») запрос от одного студента другому (F-06)
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_MatchRequests_ActivePair')
    CREATE UNIQUE INDEX UX_MatchRequests_ActivePair
        ON dbo.MatchRequests(FromUserId, ToUserId) WHERE Status = 0;
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_MatchRequests_ToUserId')
    CREATE INDEX IX_MatchRequests_ToUserId ON dbo.MatchRequests(ToUserId, Status);
GO

/* ---------- Messages ---------- */
IF OBJECT_ID(N'dbo.Messages') IS NULL
CREATE TABLE dbo.Messages (
    Id              INT IDENTITY(1,1) NOT NULL,
    MatchRequestId  INT               NOT NULL,
    SenderUserId    INT               NOT NULL,
    Body            NVARCHAR(1000)    NOT NULL,   -- до 1000 символов (F-08)
    SentAtUtc       DATETIME2(0)      NOT NULL CONSTRAINT DF_Messages_SentAtUtc DEFAULT SYSUTCDATETIME(),
    CONSTRAINT PK_Messages PRIMARY KEY (Id),
    CONSTRAINT FK_Messages_MatchRequests FOREIGN KEY (MatchRequestId) REFERENCES dbo.MatchRequests(Id),  -- NO ACTION
    CONSTRAINT FK_Messages_Users         FOREIGN KEY (SenderUserId)   REFERENCES dbo.Users(Id),          -- NO ACTION
    CONSTRAINT CK_Messages_Body CHECK (LEN(Body) BETWEEN 1 AND 1000)
);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Messages_Request_SentAt')
    CREATE INDEX IX_Messages_Request_SentAt ON dbo.Messages(MatchRequestId, SentAtUtc);   -- опрос чата каждые 3 с
GO

/* ---------- Проверка: должно вернуть 9 ---------- */
SELECT COUNT(*) AS TablesCreated
FROM sys.tables
WHERE name IN (N'Users', N'Profiles', N'Subjects', N'UserSubjects', N'Goals',
               N'UserGoals', N'Availability', N'MatchRequests', N'Messages');
GO
