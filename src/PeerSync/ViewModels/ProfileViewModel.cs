using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PeerSync.Models;
using PeerSync.Services;
namespace PeerSync.ViewModels;

// Окно с заполнением профиля

// Предмет или цель с возможностью выбора через флажок
public partial class SelectableItem : ObservableObject
{
    // Создание элемента с идентификатором, названием и состоянием выбора
    public SelectableItem(int id, string name, bool isSelected)
    {
        Id = id;
        Name = name;
        _isSelected = isSelected;
    }

    // Идентификатор и название элемента
    public int Id { get; }
    public string Name { get; }

    // Состояние выбора элемента, автоматически уведомляет интерфейс об изменении
    [ObservableProperty] private bool _isSelected;
}

// Профиль студента: никнейм, курс, группа, часовой пояс, предметы и цели
public partial class ProfileViewModel : ViewModelBase
{
    // Значение для случая, когда студент не выбрал группу
    private static readonly RefItem NoGroup = new(0, "Без группы");

    // Сервисы работы с профилем и справочниками
    private readonly IProfileService _profiles;
    private readonly IReferenceService _refs;
    private readonly UserSession _session;

    // Сохраненное расписание, которое редактируется отдельно
    private IReadOnlyCollection<int> _localCells = new List<int>();

    public ProfileViewModel(IProfileService profiles, IReferenceService refs, UserSession session)
    {
        _profiles = profiles;
        _refs = refs;
        _session = session;
    }

    // Доступные курсы обучения
    public IReadOnlyList<int> Courses { get; } = [1, 2, 3, 4, 5, 6];

    // Коллекции групп, часовых поясов, предметов и целей
    public ObservableCollection<RefItem> Groups { get; } = [];
    public ObservableCollection<TimeZoneOption> TimeZones { get; } = [];
    public ObservableCollection<SelectableItem> Subjects { get; } = [];
    public ObservableCollection<SelectableItem> Goals { get; } = [];

    // Свойства данных профиля с автоматическим уведомлением интерфейса об изменениях
    [ObservableProperty] private string _nickname = "";
    [ObservableProperty] private int? _selectedCourse;
    [ObservableProperty] private RefItem? _selectedGroup;
    [ObservableProperty] private TimeZoneOption? _selectedTimeZone;

    // Загрузка профиля и заполнение справочников
    public override async Task LoadAsync()
    {
        await RunAsync(async () =>
        {
            // Получение данных предметов, целей, групп и профиля пользователя
            var subjects = await _refs.GetSubjectsAsync();
            var goals = await _refs.GetGoalsAsync();
            var groups = await _refs.GetGroupsAsync();
            var profile = await _profiles.GetAsync(_session.User!.Id);

            // Заполнение списка групп 
            Groups.Clear();
            Groups.Add(NoGroup);
            foreach (var g in groups) Groups.Add(g);

            // Заполнение списка доступных часовых поясов
            TimeZones.Clear();
            foreach (var z in _profiles.GetTimeZones()) TimeZones.Add(z);

            // Заполнение предметов с восстановлением ранее выбранных значений
            Subjects.Clear();
            foreach (var s in subjects)
                Subjects.Add(new SelectableItem(s.Id, s.Name, profile?.SubjectIds.Contains(s.Id) == true));

            // Заполнение целей с восстановлением ранее выбранных значений
            Goals.Clear();
            foreach (var g in goals)
                Goals.Add(new SelectableItem(g.Id, g.Name, profile?.GoalIds.Contains(g.Id) == true));

            // Сохранение расписания без изменения
            _localCells = profile?.LocalCells ?? new List<int>();

            if (profile is null)
            {
                // Установка значений по умолчанию для нового профиля
                Nickname = "";
                SelectedCourse = null;
                SelectedGroup = NoGroup;
                SelectedTimeZone = TimeZones.FirstOrDefault(z => z.Id == TimeZoneInfo.Local.Id) ?? TimeZones.FirstOrDefault();

                // Подсказка о необходимости заполнить профиль
                InfoMessage = "Заполните профиль, чтобы подбирать напарников.";
            }
            else
            {
                // Восстановление сохраненных данных профиля
                Nickname = profile.Nickname;
                SelectedCourse = profile.Course;
                SelectedGroup = Groups.FirstOrDefault(g => g.Id == (profile.GroupId ?? 0)) ?? NoGroup;
                SelectedTimeZone = TimeZones.FirstOrDefault(z => z.Id == profile.TimeZoneId);
                InfoMessage = null;
            }
        });
    }

    // Команда сохранения профиля
    [RelayCommand]
    private async Task SaveAsync()
    {
        await RunAsync(async () =>
        {
            InfoMessage = null;

            // Проверка обязательных полей
            if (SelectedCourse is null) { ErrorMessage = "Выберите курс"; return; }
            if (SelectedTimeZone is null) { ErrorMessage = "Выберите часовой пояс"; return; }

            // Формирование объекта профиля из введенных и выбранных данных
            var data = new ProfileData(
                Nickname,
                SelectedCourse.Value,
                SelectedGroup is { Id: > 0 } g ? g.Id : null,
                SelectedTimeZone.Id,
                Subjects.Where(s => s.IsSelected).Select(s => s.Id).ToList(),
                Goals.Where(s => s.IsSelected).Select(s => s.Id).ToList(),
                _localCells);

            // Сохранение профиля пользователя
            var result = await _profiles.SaveAsync(_session.User!.Id, data);

            // Отображение результата сохранения
            if (result.Success) InfoMessage = "Профиль сохранен. Теперь заполните расписание в разделе «Расписание».";
            else ErrorMessage = result.Error;
        });
    }
}