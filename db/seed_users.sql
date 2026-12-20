/* PeerSync - группы, учётные записи преподавателя и администратора.
   Запускать в SSMS ПОСЛЕ применения миграции (Update-Database) и seed.sql. Можно повторно.
   Структуру таблиц (роль, группы, FullName и т.д.) создаёт миграция EF, а не этот скрипт.

   Зачем: в ТЗ единственная роль - студент, но в макетах Figma есть Преподаватель и Администратор.
   Роли в Users.Role: 0 = студент, 1 = преподаватель, 2 = администратор.

   Учётные записи (пароль хранится как PBKDF2-HMAC-SHA256, 600 000 итераций, соль 16 байт):
     admin    / Admin12345     - администратор
     teacher  / Teacher12345   - преподаватель
   Регистрация в приложении создаёт только студентов. */
USE PeerSync;
GO

/* ---------- Начальные данные ---------- */
INSERT INTO dbo.StudyGroups (Name)
SELECT v.Name
FROM (VALUES (N'9/3-РПО-24/1'), (N'9/3-РПО-24/2')) AS v(Name)
WHERE NOT EXISTS (SELECT 1 FROM dbo.StudyGroups g WHERE g.Name = v.Name);
GO

IF NOT EXISTS (SELECT 1 FROM dbo.Users WHERE Email = N'admin')
    INSERT INTO dbo.Users (Email, PasswordHash, PasswordSalt, FullName, [Role])
    VALUES (N'admin',
            CONVERT(VARBINARY(32), '0x8e41d1886e28f913e338706aca1f1ce2198d1033346b45ec4c74caee491bc61b', 1),
            CONVERT(VARBINARY(16), '0x81f06fe99bd677184693affe8ad00960', 1),
            N'Администратор', 2);
GO
IF NOT EXISTS (SELECT 1 FROM dbo.Users WHERE Email = N'teacher')
    INSERT INTO dbo.Users (Email, PasswordHash, PasswordSalt, FullName, [Role])
    VALUES (N'teacher',
            CONVERT(VARBINARY(32), '0xbe6d3249bf56c01967dcae6d6f271a294f6a8fb9b7a5752d96db682c55ea1bb9', 1),
            CONVERT(VARBINARY(16), '0x5f19d31dd57c4409680b1804c43e630f', 1),
            N'Ирина Петрова', 1);
GO

SELECT Email, FullName, [Role], IsBlocked FROM dbo.Users WHERE [Role] IN (1, 2);
GO
