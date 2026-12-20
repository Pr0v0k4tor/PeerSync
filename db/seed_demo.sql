/* PeerSync - тестовые студенты для демонстрации. Запускать после seed.sql и seed_users.sql, можно повторно.
   Пароль у всех: Student12345
     student1  Анна Фёдорова   (Программирование, Базы данных, Математика; Пн и Чт 18:00-20:00 по Чите)
     student2  Илья Кузнецов   (Базы данных, Английский язык, Программирование; Чт 18:00-20:00, Сб 15:00-17:00)
     student3  Мария Смирнова  (Математика, Физика; Вт 19:00-21:00)
   Часовой пояс у всех Чита (UTC+9), слоты в таблице Availability хранятся в UTC. */
USE PeerSync;
GO

IF NOT EXISTS (SELECT 1 FROM dbo.Users WHERE Email = N'student1')
BEGIN
    INSERT INTO dbo.Users (Email, PasswordHash, PasswordSalt, FullName, [Role])
    VALUES (N'student1', CONVERT(VARBINARY(32), '0xcc5c502263edccf05613f3ddcc939e3c19cbd619036e48ec5dd956d4927e52d5', 1), CONVERT(VARBINARY(16), '0xd698072b93ec99469b794d2148d68744', 1), N'Анна Фёдорова', 0);
    DECLARE @uid INT = SCOPE_IDENTITY();

    INSERT INTO dbo.Profiles (UserId, Nickname, Course, TimeZoneId, UtcOffsetMin, GroupId)
    VALUES (@uid, N'anna_f', 2, N'Transbaikal Standard Time', 540,
            (SELECT Id FROM dbo.StudyGroups WHERE Name = N'9/3-РПО-24/1'));
    DECLARE @pid INT = SCOPE_IDENTITY();

    INSERT INTO dbo.UserSubjects (ProfileId, SubjectId) SELECT @pid, Id FROM dbo.Subjects WHERE Name IN (N'Программирование', N'Базы данных', N'Математика');
    INSERT INTO dbo.UserGoals (ProfileId, GoalId) SELECT @pid, Id FROM dbo.Goals WHERE Name IN (N'Подготовка к экзамену', N'Совместный проект');
    INSERT INTO dbo.Availability (ProfileId, DayOfWeek, StartHourUtc, EndHourUtc) VALUES (@pid, 1, 9, 11), (@pid, 4, 9, 11);
END
GO

IF NOT EXISTS (SELECT 1 FROM dbo.Users WHERE Email = N'student2')
BEGIN
    INSERT INTO dbo.Users (Email, PasswordHash, PasswordSalt, FullName, [Role])
    VALUES (N'student2', CONVERT(VARBINARY(32), '0x54c85526ce483e5ea0fc21bb02f9b0baa71a0ebdf48fcaa2311e7710a9bf88f9', 1), CONVERT(VARBINARY(16), '0x222a3c7e5cbc17b4c5ee7b287f943417', 1), N'Илья Кузнецов', 0);
    DECLARE @uid INT = SCOPE_IDENTITY();

    INSERT INTO dbo.Profiles (UserId, Nickname, Course, TimeZoneId, UtcOffsetMin, GroupId)
    VALUES (@uid, N'ilya_k', 2, N'Transbaikal Standard Time', 540,
            (SELECT Id FROM dbo.StudyGroups WHERE Name = N'9/3-РПО-24/2'));
    DECLARE @pid INT = SCOPE_IDENTITY();

    INSERT INTO dbo.UserSubjects (ProfileId, SubjectId) SELECT @pid, Id FROM dbo.Subjects WHERE Name IN (N'Базы данных', N'Английский язык', N'Программирование');
    INSERT INTO dbo.UserGoals (ProfileId, GoalId) SELECT @pid, Id FROM dbo.Goals WHERE Name IN (N'Подготовка к экзамену');
    INSERT INTO dbo.Availability (ProfileId, DayOfWeek, StartHourUtc, EndHourUtc) VALUES (@pid, 4, 9, 11), (@pid, 6, 6, 8);
END
GO

IF NOT EXISTS (SELECT 1 FROM dbo.Users WHERE Email = N'student3')
BEGIN
    INSERT INTO dbo.Users (Email, PasswordHash, PasswordSalt, FullName, [Role])
    VALUES (N'student3', CONVERT(VARBINARY(32), '0x73ed2f4ff447e3dcafd7e9c90075d1f9a1962590ce1696cc097c63e23f01562d', 1), CONVERT(VARBINARY(16), '0xdcf68dbd1ae00345154a8ac92bedbbab', 1), N'Мария Смирнова', 0);
    DECLARE @uid INT = SCOPE_IDENTITY();

    INSERT INTO dbo.Profiles (UserId, Nickname, Course, TimeZoneId, UtcOffsetMin, GroupId)
    VALUES (@uid, N'maria_s', 3, N'Transbaikal Standard Time', 540,
            (SELECT Id FROM dbo.StudyGroups WHERE Name = N'9/3-РПО-24/1'));
    DECLARE @pid INT = SCOPE_IDENTITY();

    INSERT INTO dbo.UserSubjects (ProfileId, SubjectId) SELECT @pid, Id FROM dbo.Subjects WHERE Name IN (N'Математика', N'Физика');
    INSERT INTO dbo.UserGoals (ProfileId, GoalId) SELECT @pid, Id FROM dbo.Goals WHERE Name IN (N'Изучение новой темы');
    INSERT INTO dbo.Availability (ProfileId, DayOfWeek, StartHourUtc, EndHourUtc) VALUES (@pid, 2, 10, 12);
END
GO

SELECT Email, FullName FROM dbo.Users WHERE [Role] = 0;
GO
