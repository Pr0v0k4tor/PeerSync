namespace PeerSync.Data.Entities;

// Роль пользователя 
public enum UserRole : byte
{
    // Студент 
    Student = 0,
    // Преподаватель: просмотр студентов и групп
    Teacher = 1,
    // Администратор: пользователи и справочники
    Admin = 2
}

// Статус запроса на совместную учебу 
public enum RequestStatus : byte
{
    // Ожидает ответа
    Pending = 0,
    // Принят, открыт чат
    Accepted = 1,
    // Отклонeн
    Rejected = 2
}
