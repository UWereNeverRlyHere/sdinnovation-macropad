using System.ComponentModel;
using System.Globalization;

namespace MacroPad;

/// <summary>Interface texts. In XAML: {Binding [key], Source={x:Static local:L.T}}.</summary>
public sealed class L : INotifyPropertyChanged
{
    public static L T { get; } = new();
    public static readonly (string Code, string Name)[] Languages = [("ru", "Русский"), ("uk", "Українська"), ("en", "English")];

    public event PropertyChangedEventHandler? PropertyChanged;
    public string Language { get; private set; } = "en";
    public string this[string key] => Texts[key][Array.FindIndex(Languages, l => l.Code == Language)];

    public void Use(string? code)
    {
        code ??= CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
        Language = Languages.Any(l => l.Code == code) ? code : "en";
        PropertyChanged?.Invoke(this, new("Item[]"));
    }

    internal static readonly Dictionary<string, string[]> Texts = new()
    {
        ["app.title"] = ["Макроклавиатура", "Макроклавіатура", "Macro pad"],
        ["pad.connected"] = ["Клавиатура подключена", "Клавіатуру підключено", "Pad connected"],
        ["pad.missing"] = ["Клавиатура не подключена", "Клавіатуру не підключено", "Pad not connected"],

        ["key.topLeft"] = ["Верхняя левая клавиша", "Верхня ліва клавіша", "Top left key"],
        ["key.topRight"] = ["Верхняя правая клавиша", "Верхня права клавіша", "Top right key"],
        ["key.midLeft"] = ["Средняя левая клавиша", "Середня ліва клавіша", "Middle left key"],
        ["key.midRight"] = ["Средняя правая клавиша", "Середня права клавіша", "Middle right key"],
        ["key.bottomLeft"] = ["Нижняя левая клавиша", "Нижня ліва клавіша", "Bottom left key"],
        ["key.bottomRight"] = ["Нижняя правая клавиша", "Нижня права клавіша", "Bottom right key"],
        ["knob.left"] = ["Ручка: поворот влево", "Ручка: поворот ліворуч", "Knob: turn left"],
        ["knob.press"] = ["Ручка: нажатие", "Ручка: натискання", "Knob: press"],
        ["knob.right"] = ["Ручка: поворот вправо", "Ручка: поворот праворуч", "Knob: turn right"],

        ["knob.holdLeft"] = ["Ручка: зажать и крутить влево", "Ручка: затиснути й крутити ліворуч", "Knob: press and turn left"],
        ["knob.holdRight"] = ["Ручка: зажать и крутить вправо", "Ручка: затиснути й крутити праворуч", "Knob: press and turn right"],

        ["kind"] = ["Действие", "Дія", "Action"],
        ["kind.Program"] = ["Открыть / свернуть программу", "Відкрити / згорнути програму", "Open / minimise a program"],
        ["kind.Shortcut"] = ["Сочетание клавиш", "Сполучення клавіш", "Keyboard shortcut"],
        ["kind.Media"] = ["Медиаклавиша", "Медіаклавіша", "Media key"],
        ["kind.None"] = ["Ничего", "Нічого", "Nothing"],
        ["kind.Other"] = ["Другое (не менять)", "Інше (не змінювати)", "Other (leave as is)"],

        ["program.choose"] = ["Выбрать программу…", "Вибрати програму…", "Choose a program…"],
        ["program.none"] = ["Программа не выбрана", "Програму не вибрано", "No program chosen"],
        ["program.hint"] = [
            "Если программа не запущена, клавиша откроет её. Если окно свёрнуто или позади других, покажет. Если окно впереди, свернёт.\n\nРаботает, пока эта программа запущена (значок возле часов).",
            "Якщо програму не запущено, клавіша відкриє її. Якщо вікно згорнуте або позаду інших, покаже. Якщо вікно попереду, згорне.\n\nПрацює, поки цю програму запущено (значок біля годинника).",
            "If the program is not running, the key opens it. If its window is minimised or behind others, the key shows it. If the window is in front, the key minimises it.\n\nWorks while this app is running (icon near the clock)."],
        ["picker.title"] = ["Выбор программы", "Вибір програми", "Choose a program"],
        ["picker.search"] = ["Поиск", "Пошук", "Search"],
        ["picker.browse"] = ["Указать файл…", "Вказати файл…", "Browse…"],
        ["picker.ok"] = ["Выбрать", "Вибрати", "Choose"],
        ["picker.cancel"] = ["Отмена", "Скасувати", "Cancel"],
        ["picker.loading"] = ["Загружаю список программ…", "Завантажую список програм…", "Loading programs…"],
        ["picker.running"] = ["запущена", "запущено", "running"],
        ["picker.filter"] = ["Программы", "Програми", "Programs"],

        ["shortcut.preset"] = ["Готовые варианты", "Готові варіанти", "Presets"],
        ["shortcut.key"] = ["Клавиша", "Клавіша", "Key"],
        ["shortcut.nokey"] = ["(нет)", "(немає)", "(none)"],
        ["shortcut.record"] = ["Или нажмите сочетание здесь", "Або натисніть сполучення тут", "Or press the shortcut here"],
        ["shortcut.hint"] = ["Сочетания с Win выбирайте флажком.", "Сполучення з Win вибирайте прапорцем.", "Pick Win combinations with the checkbox."],
        ["where.pad"] = [
            "Хранится в самой клавиатуре и работает на любом компьютере.",
            "Зберігається в самій клавіатурі й працює на будь-якому комп’ютері.",
            "Stored in the pad itself and works on any computer."],
        ["where.app"] = [
            "Пока для ручки задано действие «зажать и крутить», всеми её действиями управляет эта программа. Если её закрыть, ручка перестанет работать.",
            "Поки для ручки задано дію «затиснути й крутити», усіма її діями керує ця програма. Якщо її закрити, ручка перестане працювати.",
            "While the knob has a press-and-turn action, this app runs all knob actions. If you exit the app, the knob stops working."],

        ["preset.language"] = ["Переключить язык", "Перемкнути мову", "Switch input language"],
        ["preset.copy"] = ["Копировать", "Копіювати", "Copy"],
        ["preset.paste"] = ["Вставить", "Вставити", "Paste"],
        ["preset.undo"] = ["Отменить", "Скасувати дію", "Undo"],
        ["preset.selectAll"] = ["Выделить всё", "Виділити все", "Select all"],
        ["preset.screenshot"] = ["Снимок области экрана", "Знімок області екрана", "Screen snip"],
        ["preset.desktop"] = ["Показать рабочий стол", "Показати робочий стіл", "Show desktop"],
        ["preset.lock"] = ["Заблокировать компьютер", "Заблокувати комп’ютер", "Lock the computer"],
        ["preset.taskmgr"] = ["Диспетчер задач", "Диспетчер завдань", "Task Manager"],

        ["media.00E2"] = ["Без звука", "Без звуку", "Mute"],
        ["media.00E9"] = ["Громче", "Гучніше", "Volume up"],
        ["media.00EA"] = ["Тише", "Тихіше", "Volume down"],
        ["media.00CD"] = ["Пуск / пауза", "Пуск / пауза", "Play / pause"],
        ["media.00B5"] = ["Следующий трек", "Наступний трек", "Next track"],
        ["media.00B6"] = ["Предыдущий трек", "Попередній трек", "Previous track"],
        ["media.00B7"] = ["Стоп", "Стоп", "Stop"],
        ["media.0192"] = ["Калькулятор", "Калькулятор", "Calculator"],
        ["media.other"] = ["Медиакод", "Медіакод", "Media code"],

        ["write"] = ["Записать в клавиатуру", "Записати в клавіатуру", "Write to the pad"],
        ["reload"] = ["Отменить изменения", "Скасувати зміни", "Discard changes"],
        ["autostart"] = ["Запускать вместе с Windows", "Запускати разом із Windows", "Start with Windows"],
        ["status.reading"] = ["Читаю настройки клавиатуры…", "Читаю налаштування клавіатури…", "Reading the pad…"],
        ["status.ready"] = ["Настройки прочитаны", "Налаштування прочитано", "Settings loaded"],
        ["status.changed"] = ["Есть незаписанные изменения", "Є незаписані зміни", "There are unsaved changes"],
        ["status.writing"] = ["Записываю. Не отключайте клавиатуру…", "Записую. Не від’єднуйте клавіатуру…", "Writing. Do not unplug the pad…"],
        ["status.written"] = ["Записано и проверено", "Записано й перевірено", "Written and verified"],
        ["status.repair"] = [
            "Часть таблицы клавиш повреждена. Проверьте действия и запишите их заново.",
            "Частину таблиці клавіш пошкоджено. Перевірте дії та запишіть їх знову.",
            "Part of the key table is damaged. Check the actions and write them again."],
        ["status.knob"] = [
            "С «зажать и крутить» это действие ручки не сработает. Выберите другое.",
            "Із «затиснути й крутити» ця дія ручки не спрацює. Виберіть іншу.",
            "This knob action does not work together with press and turn. Choose another."],
        ["status.noprogram"] = ["Выберите программу для отмеченных клавиш", "Виберіть програму для позначених клавіш", "Choose a program for the marked keys"],

        ["error.NotFound"] = ["Клавиатура не найдена. Подключите её.", "Клавіатуру не знайдено. Підключіть її.", "Pad not found. Plug it in."],
        ["error.OtherFirmware"] = [
            "На клавиатуре другая прошивка, эта программа с ней не работает.",
            "На клавіатурі інша прошивка, ця програма з нею не працює.",
            "The pad runs a different firmware that this app does not support."],
        ["error.NoAnswer"] = [
            "Клавиатура не отвечает. Отключите её, подключите снова и повторите.",
            "Клавіатура не відповідає. Від’єднайте її, підключіть знову й повторіть.",
            "The pad does not answer. Unplug it, plug it back in and try again."],
        ["error.UnexpectedData"] = [
            "Клавиатура прислала неожиданные данные. Ничего не записано.",
            "Клавіатура надіслала неочікувані дані. Нічого не записано.",
            "The pad sent unexpected data. Nothing was written."],
        ["error.WriteInterrupted"] = [
            "Запись прервалась. Отключите клавиатуру, подключите снова и запишите ещё раз.",
            "Запис перервався. Від’єднайте клавіатуру, підключіть знову й запишіть ще раз.",
            "Writing was interrupted. Unplug the pad, plug it back in and write again."],
        ["error.VerifyFailed"] = [
            "Проверка после записи не совпала. Не отключайте клавиатуру и запишите ещё раз.",
            "Перевірка після запису не збіглася. Не від’єднуйте клавіатуру й запишіть ще раз.",
            "The check after writing failed. Do not unplug the pad; write again."],
        ["error.PageDamaged"] = [
            "Изменилась служебная память клавиатуры. Не отключайте её и не записывайте снова: повторная запись это не исправит.",
            "Змінилася службова пам’ять клавіатури. Не від’єднуйте її й не записуйте знову: повторний запис цього не виправить.",
            "The pad's internal memory has changed. Do not unplug it or write again: writing again will not fix this."],
        ["error.Save"] = [
            "Не удалось сохранить файл настроек: он занят или защищён. Нажмите «Записать» ещё раз.",
            "Не вдалося зберегти файл налаштувань: він зайнятий або захищений. Натисніть «Записати» ще раз.",
            "Could not save the settings file: it is locked or protected. Press Write again."],
        ["error.SaveLanguage"] = [
            "Язык изменён, но пока не сохранён: файл настроек занят или защищён. Он сохранится при следующей записи в клавиатуру.",
            "Мову змінено, але ще не збережено: файл налаштувань зайнятий або захищений. Її буде збережено під час наступного запису в клавіатуру.",
            "The language is changed but not saved yet: the settings file is locked or protected. It will be saved the next time you write to the pad."],
        ["error.Load"] = [
            "Не удалось прочитать файл настроек. Закройте программу, которая его использует, и запустите эту снова.",
            "Не вдалося прочитати файл налаштувань. Закрийте програму, яка його використовує, і запустіть цю знову.",
            "Could not read the settings file. Close the program that is using it and start this one again."],
        ["error.internal"] = ["Внутренняя ошибка", "Внутрішня помилка", "Internal error"],
        ["error.elevated"] = [
            "Программа запущена от имени администратора. Windows не разрешает управлять её окном.",
            "Програму запущено від імені адміністратора. Windows не дозволяє керувати її вікном.",
            "The program runs as administrator. Windows does not allow controlling its window."],
        ["error.start"] = ["Не удалось открыть", "Не вдалося відкрити", "Could not open"],

        ["tray.open"] = ["Настройка клавиш", "Налаштування клавіш", "Key settings"],
        ["tray.exit"] = ["Выход", "Вихід", "Exit"],
        ["tray.note"] = [
            "Программа осталась возле часов, чтобы клавиши открывали программы.",
            "Програма залишилася біля годинника, щоб клавіші відкривали програми.",
            "The app stays near the clock so the keys can open programs."],
    };
}
