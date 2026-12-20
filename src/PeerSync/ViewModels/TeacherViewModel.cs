using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PeerSync.Models;
using PeerSync.Services;

namespace PeerSync.ViewModels;

// Вариант фильтрации по состоянию пары
public sealed record StateOption(string Name, PairState? State);

// Экран преподавателя
public partial class TeacherViewModel : ViewModelBase
{
    // Элементы для отображения
    private static readonly RefItem AllGroups = new(0, "Все группы");
    private static readonly RefItem AllSubjects = new(0, "Все предметы");

    // Сервисы для получения данных студентов и справочников
    private readonly ITeacherService _teacher;
    private readonly IReferenceService _refs;

    public TeacherViewModel(ITeacherService teacher, IReferenceService refs)
    {
        _teacher = teacher;
        _refs = refs;

        // Варианты фильтрации 
        States =
        [
            new StateOption("Любой статус пары", null),
            new StateOption("В паре", PairState.Paired),
            new StateOption("Ожидает ответа", PairState.Pending),
            new StateOption("Без пары", PairState.None)
        ];

        // По умолчанию
        _selectedState = States[0];
    }

    // Коллекции студентов, групп и предметов
    public ObservableCollection<StudentRow> Students { get; } = [];
    public ObservableCollection<RefItem> Groups { get; } = [];
    public ObservableCollection<RefItem> Subjects { get; } = [];

    // Список доступных фильтров по состоянию пары
    public IReadOnlyList<StateOption> States { get; }

    // Свойства фильтрации
    [ObservableProperty] private string _search = "";
    [ObservableProperty] private RefItem? _selectedGroup = AllGroups;
    [ObservableProperty] private RefItem? _selectedSubject = AllSubjects;
    [ObservableProperty] private StateOption _selectedState;
    [ObservableProperty] private string _summary = "";

    // Первичная загрузка справочников и списка студентов
    public override async Task LoadAsync()
    {
        await RunAsync(async () =>
        {
            // Получение групп и предметов из справочников
            var groups = await _refs.GetGroupsAsync();
            var subjects = await _refs.GetSubjectsAsync();

            // Заполнение списка групп
            Groups.Clear();
            Groups.Add(AllGroups);
            foreach (var g in groups) Groups.Add(g);

            // Заполнение списка предметов
            Subjects.Clear();
            Subjects.Add(AllSubjects);
            foreach (var s in subjects) Subjects.Add(s);

            // Фильтры по умолчанию
            SelectedGroup = AllGroups;
            SelectedSubject = AllSubjects;

            // Загрузка студентов с текущими фильтрами
            await LoadStudentsCoreAsync();
        });
    }

    // Команда применения выбранных фильтров
    [RelayCommand] private Task ApplyAsync() => RunAsync(LoadStudentsCoreAsync);

    // Загрузка и фильтрация списка студентов
    private async Task LoadStudentsCoreAsync()
    {
        // Формирование фильтра на основе выбранных параметров
        var filter = new TeacherFilter(
            Search,
            SelectedGroup is { Id: > 0 } g ? g.Id : null,
            SelectedSubject is { Id: > 0 } s ? s.Id : null,
            SelectedState.State);

        // Получение студентов по заданным условиям
        var rows = await _teacher.GetStudentsAsync(filter);

        // Обновление коллекции студентов
        Students.Clear();
        foreach (var r in rows) Students.Add(r);

        // Подсчет студентов по состоянию пары
        int paired = rows.Count(r => r.State == PairState.Paired);
        int pending = rows.Count(r => r.State == PairState.Pending);
        int none = rows.Count(r => r.State == PairState.None);

        // Формирование сводной статистики для отображения
        Summary = $"Всего {rows.Count} · в паре {paired} · ожидают {pending} · без пары {none}";
    }
}