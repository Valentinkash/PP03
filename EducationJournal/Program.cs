using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace EducationJournal
{
    // Модель 
    public sealed class Student
    {
        private const int MinGrade = 1;
        private const int MaxGrade = 5;
        private const int DebtThreshold = 3;

        private readonly Dictionary<string, List<int>> _grades =
            new(StringComparer.OrdinalIgnoreCase);

        private IReadOnlyDictionary<string, IReadOnlyList<int>>? _gradesView;
        private double? _cachedAverage;
        private bool? _cachedHasDebt;

        /// ФИО студента
        public string FullName { get; }

        /// Номер группы
        public string Group { get; }

        /// Оценки по предметам
        public IReadOnlyDictionary<string, IReadOnlyList<int>> Grades
        {
            get
            {
                if (_gradesView is null)
                {
                    var view = new Dictionary<string, IReadOnlyList<int>>(
                        _grades.Count, StringComparer.OrdinalIgnoreCase);
                    foreach (var (subject, list) in _grades)
                        view[subject] = list.AsReadOnly();
                    _gradesView = new ReadOnlyDictionary<string, IReadOnlyList<int>>(view);
                }
                return _gradesView;
            }
        }

        /// Создание студента
        public Student(string fullName, string group)
        {
            if (string.IsNullOrWhiteSpace(fullName))
                throw new ArgumentException("ФИО не может быть пустым", nameof(fullName));
            if (string.IsNullOrWhiteSpace(group))
                throw new ArgumentException("Группа не может быть пустой", nameof(group));

            FullName = fullName.Trim();
            Group = group.Trim();
        }

        /// Добавляет оценку по предмету
        public void AddGrade(string subject, int grade)
        {
            if (string.IsNullOrWhiteSpace(subject))
                throw new ArgumentException("Предмет не может быть пустым", nameof(subject));
            if (grade is < MinGrade or > MaxGrade)
                throw new ArgumentOutOfRangeException(
                    nameof(grade), $"Оценка должна быть от {MinGrade} до {MaxGrade}");

            if (!_grades.TryGetValue(subject, out var list))
            {
                list = new List<int>(4);
                _grades[subject] = list;
            }

            list.Add(grade);
            InvalidateCache();
        }

        /// Средний балл студента
        public double Average
        {
            get
            {
                _cachedAverage ??= _grades.Count == 0
                    ? 0
                    : _grades.Values.SelectMany(g => g).Average();
                return _cachedAverage.Value;
            }
        }

        /// Есть ли у студента задолженности
        public bool HasDebt
        {
            get
            {
                _cachedHasDebt ??= _grades.Values
                    .SelectMany(g => g)
                    .Any(g => g < DebtThreshold);
                return _cachedHasDebt.Value;
            }
        }

        /// Возвращает задолженности по предметам
        public IEnumerable<(string Subject, IReadOnlyList<int> BadGrades)> GetDebts()
        {
            foreach (var (subject, grades) in _grades)
            {
                var bad = grades.Where(g => g < DebtThreshold).ToList();
                if (bad.Count > 0)
                    yield return (subject, bad);
            }
        }

        private void InvalidateCache()
        {
            _cachedAverage = null;
            _cachedHasDebt = null;
            _gradesView = null;
        }
    }

    // Журнал 
    /// Журнал успеваемости: хранит студентов и строит отчёты
    public sealed class Journal
    {
        private readonly List<Student> _students = new();
        private readonly Dictionary<string, Student> _byName =
            new(StringComparer.OrdinalIgnoreCase);

        /// Список студентов
        public IReadOnlyList<Student> Students => _students;

        /// Пытается добавить студента в журнал
        public bool TryAddStudent(Student student, out string error)
        {
            ArgumentNullException.ThrowIfNull(student);

            if (_byName.ContainsKey(student.FullName))
            {
                error = $"Студент «{student.FullName}» уже существует.";
                return false;
            }

            _students.Add(student);
            _byName[student.FullName] = student;
            error = string.Empty;
            return true;
        }

        /// Ищет студента по ФИО
        public Student? FindStudent(string fullName) =>
            _byName.TryGetValue(fullName.Trim(), out var s) ? s : null;

        /// Строит отчёт по всем студентам
        public IReadOnlyList<StudentReport> BuildReport()
        {
            var result = new List<StudentReport>(_students.Count);
            foreach (var s in _students)
                result.Add(new StudentReport(s.FullName, s.Group, s.Average, s.HasDebt));
            return result;
        }

        ///Строит рейтинг студентов по среднему баллу
        public IReadOnlyList<(int Place, string Name, double Average)> BuildRating()
        {
            return _students
                .Select(s => (s.FullName, s.Average))
                .OrderByDescending(x => x.Average)
                .Select((x, i) => (i + 1, x.FullName, x.Average))
                .ToList();
        }

        /// Средний балл по группам
        public IReadOnlyList<(string Group, double Average)> BuildGroupAverages()
        {
            return _students
                .GroupBy(s => s.Group, StringComparer.OrdinalIgnoreCase)
                .Select(g =>
                {
                    // Средние считаем один раз в локальную переменную
                    var avg = g.Average(s => s.Average);
                    return (Group: g.Key, Average: avg);
                })
                .OrderByDescending(x => x.Average)
                .ToList();
        }
    }

    /// Строка отчёта по студенту
    public readonly record struct StudentReport(
        string Name, string Group, double Average, bool HasDebt);

    // -Консольный интерфейс
    public static class Program
    {
        private static readonly Journal Journal = new();

        // Меню действий: поиск по ключу за O(1) вместо FirstOrDefault
        private static readonly Dictionary<string, (string Title, Action Handler)> Actions = new()
        {
            ["1"] = ("Показать отчёт", PrintReport),
            ["2"] = ("Рейтинг студентов", PrintRating),
            ["3"] = ("Задолженности", PrintDebts),
            ["4"] = ("Средний балл по группам", PrintGroupAverage),
            ["5"] = ("Добавить студента", AddStudentUI),
            ["6"] = ("Выставить оценку", AddGradeUI),
        };

        public static void Main()
        {
            SeedData();

            while (true)
            {
                Console.WriteLine();
                Console.WriteLine("=== Электронный журнал ===");
                foreach (var (key, value) in Actions)
                    Console.WriteLine($"{key}. {value.Title}");
                Console.WriteLine("0. Выход");
                Console.Write("Выберите пункт: ");

                string? input = Console.ReadLine()?.Trim();

                if (input == "0") return;

                if (input is not null && Actions.TryGetValue(input, out var action))
                    action.Handler();
                else
                    Console.WriteLine("Неверный пункт меню.");
            }
        }

        private static void PrintReport()
        {
            Console.WriteLine();
            Console.WriteLine($"{"Студент",-20} {"Группа",-10} {"Средний",10} {"Долги",8}");
            Console.WriteLine(new string('-', 52));

            foreach (var r in Journal.BuildReport())
                Console.WriteLine($"{r.Name,-20} {r.Group,-10} {r.Average,10:F2} {(r.HasDebt ? "да" : "нет"),8}");
        }

        private static void PrintRating()
        {
            Console.WriteLine("\nРейтинг студентов:");
            foreach (var (place, name, avg) in Journal.BuildRating())
                Console.WriteLine($"{place}. {name} — {avg:F2}");
        }

        private static void PrintDebts()
        {
            Console.WriteLine("\nСтуденты с задолженностями:");
            bool found = false;

            foreach (var student in Journal.Students)
            {
                foreach (var (subject, bad) in student.GetDebts())
                {
                    found = true;
                    Console.WriteLine($"{student.FullName}: {subject} — [{string.Join(", ", bad)}]");
                }
            }

            if (!found) Console.WriteLine("Задолженностей нет.");
        }

        private static void PrintGroupAverage()
        {
            Console.WriteLine("\nСредний балл по группам:");
            foreach (var (group, avg) in Journal.BuildGroupAverages())
                Console.WriteLine($"{group}: {avg:F2}");
        }

        private static void AddStudentUI()
        {
            string name = ReadNonEmpty("ФИО студента: ");
            string group = ReadNonEmpty("Группа: ");

            if (Journal.TryAddStudent(new Student(name, group), out string error))
                Console.WriteLine("Студент добавлен.");
            else
                Console.WriteLine(error);
        }

        private static void AddGradeUI()
        {
            string name = ReadNonEmpty("ФИО студента: ");
            var student = Journal.FindStudent(name);

            if (student is null)
            {
                Console.WriteLine("Студент не найден.");
                return;
            }

            string subject = ReadNonEmpty("Предмет: ");

            Console.Write("Оценка (1-5): ");
            if (!int.TryParse(Console.ReadLine(), out int grade))
            {
                Console.WriteLine("Некорректная оценка.");
                return;
            }

            try
            {
                student.AddGrade(subject, grade);
                Console.WriteLine("Оценка выставлена.");
            }
            catch (Exception ex) when (ex is ArgumentException or ArgumentOutOfRangeException)
            {
                Console.WriteLine(ex.Message);
            }
        }

        private static string ReadNonEmpty(string prompt)
        {
            while (true)
            {
                Console.Write(prompt);
                string? value = Console.ReadLine()?.Trim();
                if (!string.IsNullOrEmpty(value))
                    return value;
                Console.WriteLine("Значение не может быть пустым.");
            }
        }

        private static void SeedData()
        {
            var s1 = new Student("Быков Роман", "ИС-31");
            s1.AddGrade("Математика", 4);
            s1.AddGrade("Математика", 3);
            s1.AddGrade("Программирование", 5);

            var s2 = new Student("Суматова Валентина", "ИС-21");
            s2.AddGrade("Математика", 5);
            s2.AddGrade("Программирование", 4);

            var s3 = new Student("Бакулина Анастасия", "ИС-32");
            s3.AddGrade("Математика", 2);
            s3.AddGrade("Программирование", 3);

            Journal.TryAddStudent(s1, out _);
            Journal.TryAddStudent(s2, out _);
            Journal.TryAddStudent(s3, out _);
        }
    }
}