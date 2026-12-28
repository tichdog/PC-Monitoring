# План миграции UI LiteMonitorRu с WinForms/GDI+ на WPF (.NET 8)

## 1. Карта текущего UI

| Область | Текущие файлы | Особенности |
|---|---|---|
| Запуск | `src/System/Program.cs`, `app.manifest` | WinForms `Application.Run`, single-instance mutex, `requireAdministrator`, PawnIO check, crash log |
| Главное окно | `src/UI/MainForm_Transparent.cs`, `src/UI/Helpers/MainForm*`, `src/UI/UIController.cs` | безрамочное прозрачное окно, `TopMost`, `WS_EX_TRANSPARENT`, fade-in, перетаскивание, ресайз правым краем, clamp/autohide, `WndProc` (`TaskbarCreated`, `WM_DISPLAYCHANGE`), GDI+ рендер |
| Раскладка/рендер | `src/UI/UILayout.cs`, `UIRenderer.cs`, `HorizontalLayout.cs`, `HorizontalRenderer.cs`, `src/Core/MetricItem.cs`, `UIUtils.cs` | вертикальная раскладка группами, two-column/text-only/bar элементы, горизонтальные колонки с адаптивным скрытием с конца, измерение текста через GDI+ |
| Панель задач | `src/UI/TaskbarForm.cs`, `TaskbarRenderer.cs`, `Helpers/Taskbar*.cs`, `LiteTooltipForm.cs` | Win32 `SetParent` в `Shell_TrayWnd`/`Shell_SecondaryTrayWnd`, Win10 ReBar-стратегия с поджатием task list, Win11 child-стратегия, color-key layered window, тема панели задач из реестра, tooltip при наведении |
| Меню | `src/UI/MenuManager.cs`, `Helpers/MenuMonitorHelper.cs` | контекстное меню из `settings.json`, подменю показателей, ширины/масштаба/прозрачности, скрытие блока/заголовка группы/главного заголовка |
| Настройки | `src/UI/SettingsForm.cs`, `src/UI/Settings/*` | 6 страниц, Draft-Commit: черновик `Config = live.DeepClone()`, фиксация только через `SettingsChanger.Merge` |
| Диалоги | `SpeedTestForm`, `TrafficHistoryForm`, `HardwareTrendForm`, `HardwareInfoForm`, `CleanMemoryForm`, `AboutForm`, `DownloadDialog`, `ThemeEditor/*` | GDI+ графики, DataGridView, TreeView, печать/экспорт CSV |
| Трей/уведомления | `MainFormBizHelper` (`NotifyIcon`) | меню трея, balloon, двойной клик |
| Язык/темы | `LanguageManager`, `ThemeManager`, `ThemeFileService`, `SettingsHelper` | JSON-темы v3, 9 языков, горячее переключение |
| Веб | `src/System/WebServer/*` | `/api/snapshot`, WebSocket, встраивание иконки через `System.Drawing` |
| Драйверы | `src/System/HardwareServices/DriverInstaller.cs` | ссылки только на `tichdog/LiteMonitorRu`, WinForms MessageBox/DownloadDialog |

## 2. Риски

1. **Панель задач** — самая рискованная часть: Win32 parent/child, изменение layout чужого процесса (Win10 `ReBarWindow32`/`MSTaskSwWClass`), пересоздание после `TaskbarCreated`, многоэкранность, DPI, тема. Требуется тонкий Win32-слой и сохранение стратегий Win10/Win11.
2. **Прозрачность и click-through** — нельзя тащить GDI/WinForms; WPF `AllowsTransparency` для главного окна; для панели задач допустим color-key layered host, как в текущей реализации.
3. **DPI** — WPF работает в DIP; пользовательский `UIScale` применяется как множитель к layout/шрифтам, системный DPI обрабатывается WPF. Позиционирование/autohide/clamp лучше выполнять в физических пикселях через Win32 (единая система координат на multi-monitor).
4. **Потоки** — `HardwareMonitor.UpdateAll()` выполняется в `Task.Run`, обновление UI и коллекций показателей — только в UI-потоке через `Dispatcher`/`SynchronizationContext`; без блокировки UI.
5. **Темы** — JSON-схема (`layout`, `font`, `color`, `version`) должна остаться совместимой; `ThemeManager` должен продолжить читать существующие файлы без конвертации. В WPF цвета маппятся в `System.Windows.Media.Color`/`Brush`, редактор тем пишет те же файлы.
6. **Язык** — все новые строки через `LanguageManager.T`, обновление всех 9 файлов `resources/lang/*.json`; при смене языка перестраиваются подписи, метрики и меню без перезапуска.
7. **Плагины** — динамические ключи `DASH.*`, поля ввода/цели и Draft-Commit должны сохраниться; `PluginManager` не трогаем.
8. **Тесты** — `security_fix_regression` сейчас завязан на WinForms-контролы `MonitorGroupHeader`/`MonitorPage`; тест нужно перевести на новые ViewModel-классы без потери проверяемых инвариантов (псевдонимы групп).
9. **Совместимость `settings.json`** — не менять имена/смысл свойств; `Position` сериализуется с `X`/`Y`, лишние поля игнорируются при чтении.

## 3. Целевая структура

```
src/
  System/ ...                       # бизнес-логика, HardwareMonitor, WebServer, плагины (минимум изменений)
  Core/ ...                         # Settings, ThemeManager, LanguageManager, MetricUtils, SettingsChanger
  UI/
    Wpf/
      App.xaml / App.xaml.cs        # запуск, single-instance, исключения, инициализация сервисов
      Views/
        MainWindow.xaml(.cs)        # прозрачное главное окно
        TaskbarWindow.xaml(.cs)     # окно панели задач (Win32 host)
        SettingsWindow.xaml(.cs)
        Dialogs/                    # ThemeEditor, Trend, Traffic, SpeedTest, HardwareInfo, CleanMemory, About, Download, ColorPicker
        Controls/                   # PanelSurface, TrendChartControl, ThemePreviewControl
      ViewModels/
        ObservableObject.cs, RelayCommand.cs
        PanelViewModel.cs / PanelLayoutEngine.cs
        TaskbarViewModel.cs
        Settings/ (MainPanel, Taskbar, Monitor, Threshold, System, Plugin)
        ThemeEditorViewModel.cs, TrendViewModel.cs, TrafficViewModel.cs, ...
      Services/
        AppController.cs            # оркестратор: темы, язык, настройки, оповещения, веб-сервер, плагины
        MonitorCoordinator.cs       # фоновое обновление HardwareMonitor + Dispatcher
        TrayIconService.cs          # Shell_NotifyIcon (без WinForms)
        MenuBuilderService.cs       # WPF ContextMenu
        WindowPositionService.cs    # физические координаты, clamp, autohide, topmost
      Win32/
        NativeMethods.cs, WindowHelper.cs, MonitorHelper.cs, TaskbarWinHelper.cs, TaskbarStrategyWin10/11.cs
```

### ViewModel-слой
- `ObservableObject`/`RelayCommand` — базовые MVVM-примитивы без внешних зависимостей.
- `PanelLayoutEngine` — чистая (тестируемая) логика вертикальной/горизонтальной раскладки: адаптивная ширина, скрытие колонок с конца, пустое место при избытке ширины, режимы памяти, multi-device ключи.
- `PanelViewModel` — хранит `MetricItem`/группы/колонки, обновляет значения в UI-потоке, применяет темы/язык.
- `SettingsViewModel` + page ViewModels — редактируют только `Draft`; `Apply` вызывает `SettingsChanger.Merge(live, draft)`, `Save`, `AppController.ApplyAllSettings`.
- Диалоги — собственные ViewModels (Trend/Traffic/SpeedTest/Plugin/ThemeEditor), где бизнес-логика отделена от XAML.

## 4. Этапы и коммиты

1. **Аудит и план** — этот документ.
2. **Каркас WPF** — `UseWPF=true`, `App.xaml`, `MainWindow.xaml`, перенос запуска/исключений/трея, временный адаптер для переходного периода, минимальные изменения логики.
3. **Главное окно** — WPF-окно, вертикальный/горизонтальный режим, адаптивная раскладка, ресайз, ПКМ-скрытие, темы/DPI/масштаб, анимация, режимы памяти, multi-device, новое контекстное меню, `AppController`/`PanelViewModel`.
4. **Панель задач** — WPF-окно + Win32 host, стратегии Win10/Win11, многоэкранность, `TaskbarCreated`, tooltip, двойной клик, ПКМ-меню.
5. **Настройки и диалоги** — все страницы настроек (Draft-Commit), редактор тем с живым предпросмотром, история/трафик/тест скорости/железо/очистка ОЗУ/О программе/диалог загрузки, трей-меню, локализация новых строк.
6. **Зачистка** — `UseWindowsForms=false`, удаление WinForms/GDI+ кода и зависимостей `System.Drawing`, обновление тестов и документации, финальная сборка/проверки.
