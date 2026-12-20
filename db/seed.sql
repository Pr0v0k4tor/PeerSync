/* PeerSync - начальное наполнение справочников (предметы и цели)
   Запускать в SSMS ПОСЛЕ применения миграции (Update-Database). Можно повторно. */
USE PeerSync;
GO

INSERT INTO dbo.Subjects (Name)
SELECT v.Name
FROM (VALUES
    (N'Математика'),
    (N'Дискретная математика'),
    (N'Физика'),
    (N'Информатика'),
    (N'Программирование'),
    (N'Базы данных'),
    (N'Алгоритмы и структуры данных'),
    (N'Английский язык'),
    (N'Русский язык'),
    (N'История'),
    (N'Экономика'),
    (N'Операционные системы'),
    (N'Компьютерные сети')
) AS v(Name)
WHERE NOT EXISTS (SELECT 1 FROM dbo.Subjects s WHERE s.Name = v.Name);
GO

INSERT INTO dbo.Goals (Name)
SELECT v.Name
FROM (VALUES
    (N'Подготовка к экзамену'),
    (N'Подготовка к зачёту'),
    (N'Совместный проект'),
    (N'Изучение новой темы'),
    (N'Курсовая работа'),
    (N'Подготовка к собеседованию')
) AS v(Name)
WHERE NOT EXISTS (SELECT 1 FROM dbo.Goals g WHERE g.Name = v.Name);
GO

SELECT (SELECT COUNT(*) FROM dbo.Subjects) AS Subjects,
       (SELECT COUNT(*) FROM dbo.Goals)    AS Goals;
GO
