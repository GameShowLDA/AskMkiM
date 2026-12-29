# AskMkiM Architecture Map

> This file is a navigation and architecture index, not the source of truth.
> Start here before broad repository exploration.
> For targeted tasks, use this map to identify the relevant code and inspect that code directly.
> If this map conflicts with the current source code, the source code wins and this map must be updated.

Карта описывает текущее состояние production-кода. Целевая архитектура и план
миграции находятся отдельно в `docs/architecture/clean-architecture.md` и не должны
смешиваться с фактическими runtime-связями, зафиксированными здесь.

## Quick Navigation

Экспорт диагностики за день: кнопка перед текущим пользователем в `MainWindow/MainWindow.xaml`
→ `MainWindow/MainWindow.DailyReport.cs` → `UI/Controls/DailyReportDateWindow.xaml`
→ переиспользуемый `UI/Controls/Calendar/CalendarControl.xaml`
с индикацией доступности по каталогам протоколов и логов (полная дата содержит оба набора данных)
→ SaveFileDialog → `Ask.Diagnostics/Services/DailyReportService.cs`. ZIP содержит `Protocols`
из дневного каталога `ExecutionProtocolHistoryService.GetHistoryDirectory()`, `Logs` из
`AppContext.BaseDirectory/logs/yyyy-MM-dd`, `CrashReports` из настроенного `CrashPackageOptions.Path`
(пакеты с префиксом `yyyyMMdd_`) и `report.json` с замечаниями. Логи сбрасываются через NLog перед сбором;
файлы читаются с FileShare.ReadWrite/Delete до длины на момент открытия. Архив формируется во временном
файле рядом с назначением и переносится после закрытия ZIP. Экспорт доступен из общей панели;
содержимое протоколов не расшифровывается и не зависит от роли экспортирующего пользователя.
Иконка `Ask.UI/Shared/Components/Icons/DailyReportIcon.xaml` использует SemiIconDownload из Semi.Avalonia,
Size/Foreground и анимации общей кнопки; лицензия сохранена рядом. Соседние иконки не заменяются.
Результат сохранения и ошибка показываются через `NotificationHostService`; окно выбора даты использует
безрамочный shell, тематические brushes, шрифты и стили кнопок существующих диалогов `Ask.UI`.

| Нужно изменить | Сначала смотреть | Затем смотреть |
| --- | --- | --- |
| Подсказки оконных кнопок, выполнения, поиска и раскрытия разделов | `UI/Style.xaml` — общий тематический ToolTip; целевая XAML-разметка | `MainWindow/MainWindow.xaml` (WindowState), `Ask.UI/Components/ProtocolListBox/ProtocolListBoxUI.xaml` (IsChecked), оба `ArrowButton.xaml` в `UI/Icon/` и `Ask.UI/Shared/Components/Icons/` (IsArrowUp=True означает скрытый раздел); локальный ToolTip компонента имеет приоритет над его стилем |
| Undo/Redo редактора и Alt+Backspace / Alt+Shift+Backspace | Конструкторы обоих `TextEditorUI.xaml.cs` в `UI/Controls/TextEditorControl/` и `Ask.UI/Controls/TextEditorControl/` | `TextArea.InputBindings` → `ApplicationCommands.Undo/Redo` → штатная история AvalonEdit; `TextEditorUI.Hotkeys.cs` сохраняет Ctrl+Shift+Z; `Ask.UI.UnitTests/Controls/TextEditorControl/UndoRedoShortcutTests.cs` |
| Изменённость документа, сохранение и запрос при закрытии | `UI/Services/FileManager/DocumentTextState.cs`, `FileCompareService.cs` | `UI/Components/MultiEditorMethods/SaveFileManager.cs`, `UI/Services/DockItemService.cs`, `ControlManager.cs`, `MainWindow/Services/WindowService.cs`; [полная цепочка](#document-saving-and-close-confirmation) |
| Зависание после закрытия исполнителя / перетаскивания протокола | [Расследование и воспроизведение](investigations/docking-freeze-2026-10-29.md) | `UI/Controls/Runner/RunControl.xaml.cs`, `UI/Windows/WpfDocking/Windows/Docking/Primitives/DockManager.WindowHandler.cs`, `MainWindow/App.xaml.cs`, `Ask.Diagnostics/Infrastructure/JsonFileWriter.cs` |
| Модель и чтение истории выпусков JSON | `Ask.Support/ReleaseNotes/ReleaseNotesReader.cs` | `ReleaseNotesModel.cs`, `ReleaseChangeModel.cs`, `ReleaseChangeCategory.cs` в той же папке; [история выпусков](#release-notes-catalog) |
| «Что нового» в меню и справке, HTML истории | `MainWindow/ViewModels/SettingsViewModel.cs`, `Ask.Support/ReleaseNotes/ReleaseNotesHtmlRenderer.cs` | `SettingsService.HelpOpenReleaseNotes`, `HelpProvider.ShowHelp`, middleware `HelpServer`, узел ReleaseNotes в `AppHelp/ru/index.html`; [история выпусков](#release-notes-catalog) |
| Кнопка «Что нового» на главном экране и отметки просмотра | `Ask.UI/Features/ReleaseNotes/Views/ReleaseNotesPrompt.xaml(.cs)` | `Ask.Support/ReleaseNotes/ReleaseNotesReadStateStore.cs`, `AppHelp/release-notes.js`, POST middleware `HelpServer`; [история выпусков](#release-notes-catalog) |
| Скорость поиска, кэш переходов, массовая замена, поиск в выделении, regex | `UI/Components/MultiEditorMethods/TextSearchManager.Navigation.cs`, `Ask.Core/Services/TextSearch/TextSearchEngine.cs` | `TextMarkerService.SetSearchMarkers`, `Ask.UI/Features/FileComparison/Views/ComparisonSearchIndex.cs`; [замеры](architecture/text-search-performance.md) |
| Подключение поиска к новому компоненту | `Ask.Core/Shared/Interfaces/UiInterfaces/ITextSearchTarget.cs`, `Ask.UI/Shared/Search/SearchTarget.cs` | `Ask.Core/Services/TextSearch/`, `Ask.UI/Shared/Search/SearchTarget.cs`; [поиск](#pluggable-text-search), `docs/architecture/text-search.md` |
| Сравнение открытых файлов | `MainWindow/MainWindow.xaml`, `MainWindow/Events/UiEventsBinder.cs` | `MainWindow/ViewModels/FileViewModel.cs`, `MainWindow/Services/FileService.cs`, `Ask.UI/Features/FileComparison/Views/FileCompareSelectionControl.xaml(.cs)`; [сравнение файлов](#file-comparison-ui) |
| Уведомления о делах на сегодня | `MainWindow/MainWindow.TodayTasks.cs`, `MainWindow/MainWindow.xaml` | `CalendarNoteService.Load/SetCompleted`, `CalendarControl.Completion_Click`; [заметки](#calendar-notes) |
| Заметки календаря | `UI/Controls/Calendar/CalendarControl.xaml.cs`, `CalendarControl.xaml` | `Ask.Core/Services/Calendar/CalendarNoteService.cs`, `CalendarNote.cs`; [заметки](#calendar-notes) |
| Запуск приложения | `MainWindow/App.xaml.cs`, `MainWindow/Init/PreStartupInitializer.cs` | `MainWindow/Init/DatabaseInitializer.cs`, `MainWindow/Engine/AppServices.cs`, `MainWindow/MainWindow.xaml.cs` |
| Версия, история коммитов и идентификация сборки | `Directory.Build.targets`, `Ask.Core/Services/App/ApplicationBuildInfo.cs` | `Ask.UI/Features/BuildDiagnostics/Views/BuildHistoryWindow.xaml`, `UI/Controls/EmptyWorkspace/EmptyWorkspaceView.xaml.cs`, `MainWindow/Init/PreStartupInitializer.cs`, `Ask.Diagnostics/Collectors/SystemInfoCollector.cs`, `Ask.Core/Services/Protocols/ExecutionProtocolHistoryService.cs` |
| Автономное офлайн-обновление | `tools/AskMkiM.Updater.Builder/`, `tools/AskMkiM.Updater.Stub/` | `tools/AskMkiM.Updater.Core/`, `tools/AskMkiM.Updater.Core.Tests/`, `tools/AskMkiM.Updater/README.md`; [поток обновления](#offline-update-flow) |
| DI и composition root | `MainWindow/Init/PreStartupInitializer.cs` | `Ask.Diagnostics/Extensions/ServiceCollectionExtensions.cs`, `Ask.Core/Services/App/ServiceLocator.cs`, `MainWindow/Engine/AppServices.cs` |
| Трансляция программы контроля | `MainWindow/Services/TranslationServices.cs` | `Ask.Engine/ControlCommandAnalyser/CommandTranslationManager.cs`, `Ask.Engine/ControlCommandAnalyser/Parser/`, `Ask.Engine/ControlCommandAnalyser/Formatter/`, `Ask.Engine/ControlCommandAnalyser/Validation/` |
| Единицы времени ПТ/ОТ, СИ/ПИ и диагностика запрещённой выдержки | `Ask.Engine/ControlCommandAnalyser/Parser/Common/HelperParserParametr/TimeParser.cs`, `Ask.Engine/ControlCommandAnalyser/Parser/Common/Helpers/TimeManager.cs`, `Ask.Engine/ControlCommandAnalyser/Parser/Common/Processors/TimeProcessor.cs` | `Ask.Core/Shared/Interfaces/ParserInterfaces/IHasTime.cs`, `PiSiSplitter.cs`, `TimeFormatter.cs`, `PtCommandExecutor.cs`, `OtCommandExecutor.cs`; [контракт времени](#command-time-contract) |
| ВШ, явные адреса ПТ/ОТ, СК, ВИ | `Ask.Engine/ControlCommandAnalyser/Validation/ExplicitBusPointsValidator.cs`, `Ask.Engine/ControlCommandAnalyser/Parser/Common/HelperParserParametr/VshBusAssignment.cs` | `Ask.Engine/ControlCommandExecutor/Execution/RelayBusSelection.cs`, `Ask.Engine/ControlCommandExecutor/Execution/EquipmentService.cs`, `Ask.Engine/ControlCommandExecutor/Executors/RmCommandExecutor.cs`; [трансляция](#explicit-bus-translation), [исполнение](#explicit-bus-execution) |
| Диагностика текста при вводе | `Ask.UI/Controls/TextEditorControl/Diagnostics/LiveDiagnosticsController.cs` | `Ask.Engine/ControlCommandAnalyser/CommandTranslationManager.Diagnostics.cs`, `SourceDiagnostic.cs`, `Ask.UI/Controls/TextEditorControl/Diagnostics/DiagnosticUnderlineRenderer.cs`, оба `TextEditorUI.xaml.cs` |
| Контекстное исправление предупреждений | `Ask.UI/Controls/TextEditorControl/Suggestions/InlineCommandSuggestionController.cs` | `WarningSourceSuggestionFactory`, `LiveDiagnosticsController`, `SourceDiagnostic`, оба `TextEditorUI.xaml.cs` |
| Исполнение программы контроля | `UI/Controls/Runner/RunControl.xaml.cs` | `Ask.UI/Features/ProtocolNew/Execution/ActionExecutor.cs`, `Ask.Engine/ControlCommandExecutor/Execution/CommandExecutionManager.cs` |
| Общая docking-область исполнителя | `UI/Controls/Runner/RunControl.xaml`, `RunControl.Docking.cs` | [Runner docking layout](#runner-docking-layout), `Ask.UI/ThirdParty/AvalonDock/Integration/ExecutionWorkspace/`, `RunnerDocumentStyle` |
| AvalonDock и его интеграционный слой | `Ask.UI/ThirdParty/AvalonDock/Integration/ExecutionWorkspace/ExecutionWorkspaceControl.xaml(.cs)` | [AvalonDock execution workspace](#avalondock-execution-workspace), `tools/ExecutionWorkspacePrototype/`, `Ask.UI/ThirdParty/AvalonDock/source/` |
| Редактирование исходника в исполнителе, сохранение и повторная трансляция | `UI/Controls/Runner/RunControl.Source.cs`, `MainWindow/Services/TranslationServices.cs` | [Runner source editing](#runner-source-editing), `UI/Services/DockItemService.cs`, `UI/Components/MultiEditorMethods/SaveFileManager.cs` |
| Нагрузка UI при заполнении протокола во вложенных панелях | `UI/Windows/WpfDocking/Windows/SplitContainer.cs` | [Docking layout measurement](#docking-layout-measurement), `SplitContainerMeasureTests`, режим `protocol-layout` в `tools/DockingFreezeRepro` |
| Алгоритм конкретной команды | `Ask.Engine/ControlCommandExecutor/Executors/` | `Ask.Engine/ControlCommandExecutor/BaseStrategies/`, `Ask.Engine/ControlCommandExecutor/Execution/EquipmentService.cs` |
| Пауза, шаг, остановка, переход к выбранной или следующей команде | `Ask.UI/Features/ProtocolNew/Execution/ActionExecutor.cs` | `Ask.Core/Services/App/StepControlManager.cs`, `Ask.Engine/ControlCommandExecutor/Execution/CommandExecutionManager.cs`, `Ask.Engine/ControlCommandExecutor/Execution/BreakpointHandler.cs`, `Ask.Engine/ControlCommandExecutor/Execution/CommandJumpService.cs` |
| Горячие клавиши и диагностика кнопок выполнения | `Ask.UI/Features/ProtocolNew/Hotkeys/ProtocolHotkeyController.cs`, `MainWindow/HotkeyBindings/MenuHotkeyBinder.cs` | `Ask.UI/Controls/ProtocolNew/ProtocolUI.ButtonManager.cs`, `Ask.LogLib/LoggerUtility.cs`; отдельный `logs/yyyy-MM-dd/input.log` и сводный `all.log` |
| Холостой режим и симуляция ошибок | `Ask.Core/Services/Config/AppSettings/ExecutionConfig.cs`, `IdleMeasurementErrorSimulator.cs`, `IdleHardwareErrorSimulator.cs` | `UI/Controls/Settings/Execution/ExecutionControl.xaml`, целевой manager/adapter в `Ask.Device.*`, конкретный executor/strategy |
| Ошибка оборудования и интерактивный повтор | `Ask.Core/Services/UI/UserActionHelper.cs` | `Ask.Core/Services/UI/EquipmentExecutionContext.cs`, `Ask.UI/Controls/ProtocolNew/ProtocolUI.cs`, целевой adapter/manager/transport |
| Runtime-настройки повтора и остановки при ошибке | `UI/Controls/Runner/RunControl.xaml`, `RunControl.xaml.cs` | `Ask.Core/Services/Config/AppSettings/ExecutionConfig.cs`, `ControlProgramCommandExecutionContext.cs`, `Ask.Core/Services/UI/UserActionHelper.cs`, `Ask.UI/Controls/ProtocolNew/ProtocolUI.cs` |
| Нет ответа устройства вместо брака | `Ask.Core/Services/Errors/Device/DeviceNoResponseException.cs`, `Ask.Core/Services/UI/UserActionHelper.cs` | UDP/TCP/COM/VISA transports, `AdapterMeasurementResult.cs`, `ProtocolEntryOutputService.cs`, `TestError.IsNoResponse`, `InspectionProtocolBuilder.cs`; [путь отсутствия ответа](#отсутствие-ответа-устройства) |
| МКР и точки | `Ask.Core/Shared/Interfaces/DeviceInterfaces/RelaySwitchModule/` | `Ask.Device.Application/FunctionAdapters/ModuleRelayControl/`, `Ask.Device.Runtime/Function/ModuleRelayControl/`, `Ask.Device.Emulator/ModuleRelayControl/` |
| Устройство коммутации | `Ask.Core/Shared/Interfaces/DeviceInterfaces/SwitchingDevice/` | `Ask.Device.Application/FunctionAdapters/DeviceBusCommutation/`, `Ask.Device.Runtime/Function/DeviceBusCommutation/` |
| Быстрый мультиметр | `Ask.Core/Shared/Interfaces/DeviceInterfaces/Multimeter/` | `Ask.Device.Runtime/Device/KeysightDevice.cs`, `Ask.Device.Runtime/Device/MultimeterB7783.cs`, `Ask.Device.Runtime/Function/Base/Multimeter/` |
| Повторы чтения мультиметра и скрытая идентификация | `Ask.Device.Runtime/Function/Base/Multimeter/Measurements/Common/MultimeterMeasurementQuery.cs` | `MeasurementBase.cs`, `ContinuityMeasurementBase.cs`, `AdapterMeasurementResult.cs` в той же подсистеме; `Ask.Engine.UnitTests/DeviceRuntime/MultimeterMeasurementRecoveryTests.cs` |
| Диапазоны напряжения ППУ, шаг и исключения | `Ask.Core/Shared/DTO/Devices/Breakdown/VoltageRange.cs`, `Ask.Device.Runtime/Device/GPT79904.cs` | [Диапазоны GPT](#breakdown-voltage-ranges), `VoltageManagment.cs`, `PiVoltageProcessor.cs`, `SiVoltageProcessor.cs`, `AppDbContext.Device.cs` |
| Пробойная установка GPT | `Ask.Device.ResponseProcessor/BreakdownTester/`, `Ask.Core/Shared/Interfaces/DeviceInterfaces/BreakdownTester/` | `Ask.Device.Application/FunctionAdapters/GPT/`, `Ask.Device.Runtime/Function/GPT/`, `Ask.Device.Runtime/Device/GPT79904.cs` |
| Источник напряжения/тока | `Ask.Core/Shared/Interfaces/DeviceInterfaces/PowerSourceModule/` | `Ask.Device.Application/FunctionAdapters/ModuleVoltageCurrent/`, `Ask.Device.Runtime/Function/ModuleVoltageCurrentSource/` |
| Внешний источник питания Б5-108, общий контракт источников | `Ask.Core/Shared/Interfaces/DeviceInterfaces/PowerSupply/IPowerSupply.cs`, `Ask.Device.Runtime/Device/B5108.cs` | `Ask.Device.Runtime/Function/B5108/`, `Ask.Device.Application/FunctionAdapters/B5108/`; [контракты и выполнение](#programmable-power-supply-contracts) |
| Самоконтроль напряжения Б5-108 | `Ask.Device.Runtime/Function/B5108/SelftTest/SelfTestManager.cs` | [самоконтроль Б5-108](#самоконтроль-б5-108), `Ask.Device.ResponseProcessor/PowerSupply/PowerSupplySelfTestMessages.cs` |
| БД и сервисный UI внешних источников питания | `Ask.DataBase.Engine/Static/Devices/PowerSupplies.cs`, `Ask.UI/Features/ServiceTools/PowerSupply/PowerSupplyControl.xaml(.cs)` | DTO/service/mapper, `AdminServices.GetPowerSuppliesAsync`, общая форма конфигурации; [полная цепочка](#programmable-power-supply-contracts) |
| Добавление Б5-108, IP и рабочие пределы U/I выбранного тестера | `Ask.UI/Features/EquipmentConfiguration/PowerSupply/PowerSupplySettingsControl.xaml(.cs)` | `PowerSupplyWindow`, общий `DeviceSettingsControl`, hosting partial `.PowerSupply.cs`, `PowerSupplyDto`, `PowerSupplyMapper`; [цепочки](#programmable-power-supply-contracts) |
| Шасси и питание | `Ask.Core/Shared/Interfaces/DeviceInterfaces/Chassis/` | `Ask.Device.Runtime/Device/ManagerChassis.cs`, `Ask.Device.Runtime/Function/ManagerChassis/`, `Ask.Device.Emulator/Chassis/`, `UI/Components/PowerButton.xaml.cs` |
| UPS | `Ask.Core/Shared/Interfaces/DeviceInterfaces/UninterruptiblePowerSupply/` | `Ask.Device.Application/FunctionAdapters/MikUps1101rRm/`, `Ask.Device.Runtime/Function/MikUps1101rRm/` |
| COM | `Ask.Device.Runtime/Base/Device/DeviceWithCOM.cs` | `Ask.Device.Communication/Com/Protocols/ComProtocol.cs`, `Ask.Device.Communication/Com/Configuration/SerialPortCustom.cs` |
| TCP/UDP/USB | `Ask.Device.Runtime/Base/Device/` | `Ask.Device.Communication/Ethernet/`, `Ask.Device.Communication/Usb/`, runtime `Ask.Device.Runtime/Function/Base/Connected/` |
| Конфигурация устройств | `UI/Controls/Settings/DeviceConfig/` | `Ask.DataBase.Engine/Static/Devices/`, `Ask.DataBase.Engine/Services/DeviceEngine.cs`, `Ask.DataBase.Provider/Services/Devices/` |
| База данных | `Ask.DataBase.Provider/Context/AppDbContext*.cs` | `Ask.DataBase.Provider/Initialization/DatabaseInitializationService.cs`, `Ask.DataBase.Engine/Services/DeviceEngine.cs` |
| Настройки выполнения/протокола/UI | `Ask.Core/Services/Config/` | `Ask.DataBase.Engine/Static/Settings/`, `Ask.DataBase.Provider/Services/Settings/`, `MainWindow/Init/DatabaseInitializer.cs` |
| Фиксированные задержки оборудования | `UI/Controls/Settings/Delays/DelaySettingsControl.xaml`, `Ask.Core/Services/Config/AppSettings/DelaySettingsFileService.cs` | `Ask.Core/Shared/DTO/Settings/DelaySettings.cs`, `Ask.Core/Shared/Metadata/Static/Delays/`, `Ask.Protocol.Messages/EntryPoints/ExecutionMessages.cs` |
| Протокол выполнения | `Ask.UI/Controls/ProtocolNew/ProtocolUI*.cs` | `Ask.UI/Features/ProtocolNew/Protocol/`, `Ask.Core/Services/Protocols/ExecutionProtocolHistoryService.cs` |
| Имя и источник программы в итоговом протоколе | `Ask.Core/Shared/DTO/Protocol/ProtocolModel.cs` (`GetProgramDescription`) | `SourceArchiveName`: `ArchiveControl.RunSelectedFileInExecutorAsync` → event → editor → `TranslationServices.PrepareRun` → `RunControl` → `CommandExecutionManager`; [источник](#источник-программы-в-заголовке-протокола) |
| Формирование унифицированных сообщений протокола | `Ask.Protocol.Messages/EntryPoints/` | `Ask.Protocol.Messages/Builders/`, `Ask.Protocol.Messages/Show/`; сообщения executor-команд, блоков проверки, оборудования, измерений, допустимых диапазонов и ошибок UI-валидации формируются централизованно |
| Форматы `.asktrace/.askresult/.askreport` | `Ask.Core/Services/Protocols/ExecutionProtocolHistoryService.cs` | `Ask.Core/Shared/Metadata/Static/ProtocolFileExtensions.cs`, `Ask.UI/Features/ProtocolNew/Protocol/ProtocolStorageService.cs` |
| Печать протокола | `Ask.UI/Features/ProtocolNew/Protocol/ProtocolCompletionService.cs` | `Ask.UI/Features/ProtocolNew/Execution/ExecutionFinalizer.cs`, `Ask.Core/Services/Config/AppSettings/ProtocolConfig.cs`, `PrintUtility` usages |
| Метрология | `MainWindow/Services/MetrologyService.cs` | `Ask.Core/Services/Metrology/MetrologyControlFactory.cs`, `Ask.UI/Controls/ExecutorControls/MetrologyControls/`, `Ask.Engine/Tests/Metrology/` |
| Самоконтроль и инженерные тесты | `MainWindow/Services/TestService.cs`, `MainWindow/Services/SelfTestServices.cs` | `Ask.Device.Runtime/Function/*/SelfCheck/`, `Ask.Protocol.Messages/EntryPoints/SelfTestMessages.cs`, `Ask.UI/Controls/ExecutorControls/TestsControls/`, `Ask.Engine/Tests/` |
| Внешний вид полосы команд/ошибок, подсказки и прокрутка протокола | `Ask.UI/Controls/TextEditorControl/ErrorOverviewBar.xaml`, `ErrorOverviewBar.Properties.cs` | [Настройка ErrorOverviewBar](controls/ErrorOverviewBar.md), `Ask.UI/Components/ProtocolListBox/ProtocolListBoxUI.OverviewProperties.cs` |
| Ошибки трансляции | `Ask.Core/Services/Errors/Translation/` | целевой parser/validator, `Ask.UI/Controls/ErrorList/`, `UI/Controls/ErrorList/` |
| Crash reports | `MainWindow/App.xaml.cs`, `MainWindow/Init/PreStartupInitializer.cs`, `MainWindow/Services/TranslationServices.cs` | `Ask.Diagnostics/Services/CrashPackageService.cs`, `Ask.Diagnostics/Services/ExceptionDiagnosticReporter.cs`, `Ask.Diagnostics/Collectors/` |
| Архивы APK/APKW | `Ask.UI/Features/Archive/` | `Ask.Core/Services/FileFormats/Apk/`, `MainWindow/Services/Conversion/` |
| Рабочее пространство и вкладки | `UI/Components/MultiEditorControl.xaml.cs` | `UI/Components/MultiEditorMethods/FileManager.cs`, `UI/Services/`, `MainWindow/Services/MultiWindowService.cs` |
| Автоматическая блокировка | `MainWindow/MainWindow.AutoLock.cs`, `Ask.Core/Services/App/InactivityLockPolicy.cs` | `ExecutionRunGuard.GetActivity`, `UiSettingsControl`, `UserInterfaceConfig`, `RoleLoginWindowManager`; [таймер](#automatic-inactivity-lock) |
| Роли и права | `MainWindow/Init/RoleApplicationConfigurator.cs` | `Ask.Core/Services/Config/AppSettings/RoleAuthorizationConfig.cs`, `Ask.UI/Features/RoleManagement/` |
| Фон главного окна и выделение меню | `MainWindow/MainWindow.xaml`, `UI/Controls/EmptyWorkspace/EmptyWorkspaceView.xaml` | `UI/Resources/Theme/{dark,light}.xaml`, `UI/Resources/Theme/{dark,light}.custom.xaml`, `UI/Components/MultiWindowControl.xaml` |
| Административные и сервисные утилиты | `MainWindow/MainWindow.xaml`, `MainWindow/ViewModels/AdminViewModel.cs`, `MainWindow/Services/AdminServices.cs` | `UI/Controls/AdminPanel/ServiceUtilitiesControl.xaml`, `UI/Controls/AdminPanel/SetCommand.xaml`, `Ask.UI/Features/ServiceTools/{Gpt,Chassis,SwitchingDevice}/`, `UI/Controls/AdminPanel/DataBaseView.xaml` |
| Debug-доступ текущего пользователя | `Ask.Core/Services/Config/AppSettings/DebugAccessConfig.cs` | `RoleAuthorizationConfig.cs`, `SystemStateEvents.DebugRightsChanged`, оба `ErrorListControl.xaml.cs`, `ProtocolEntryOutputService.cs` |
| События между подсистемами | `Ask.Core/Services/EventCore/Services/EventAggregator.cs` | `Ask.Core/Services/EventCore/Adapters/`, `Ask.Core/Services/EventCore/Events/`, `MainWindow/Events/` |
| Встроенная справка и окно | `Ask.Support/HelpViewerWindow.cs`, `Ask.Support/HelpBrowserWindow.xaml(.cs)` | `Ask.Support/HelpServer.cs`, `Ask.Support/HelpProvider.cs`, `Ask.Support/AppHelp/` |

## Runtime Flow Index

- [Внешний источник: БД → runtime → root-сервисная панель](#programmable-power-supply-contracts)

- [Чтение JSON истории выпусков без UI](#release-notes-catalog)
- [Подключаемый поиск и существующий поиск редактора](#pluggable-text-search)
- [Calendar notes CRUD](#calendar-notes)
- [Сравнение открытых файлов](#file-comparison-ui)
- [Application startup](#application-startup-flow)
- [Document saving and close confirmation](#document-saving-and-close-confirmation)
- [Database initialization](#database-startup-flow)
- [Translation](#translation-flow)
- [Control-program execution](#control-program-execution-flow)
- [Command dispatch and emergency completion](#command-dispatch-flow)
- [Equipment resolution](#equipment-resolution-flow)
- [Device materialization from SQLite](#device-materialization-flow)
- [Real equipment command](#real-equipment-command-flow)
- [Idle execution](#real-idle)
- [Metrology](#metrology-flow)
- [Protocol generation, save and print](#protocol-flow)
- [Error propagation and retry](#equipment-error-flow)
- [Crash diagnostics](#crash-diagnostics-flow)
- [Automatic inactivity lock](#automatic-inactivity-lock)
- [Authentication and Debug access](#authentication-and-debug-access-flow)

## Automatic Inactivity Lock

### Purpose

Блокировка с существующим выбором роли/пароля после отсутствия ввода в WPF-приложении.
Не использует системный hook или GetLastInputInfo: ввод в других приложениях не сбрасывает отсчёт.

### Entry Points / Files

- `MainWindow/MainWindow.AutoLock.cs`: `InitializeAutoLock` из конструктора shell;
  `AutoLock_PreProcessInput`, `AutoLock_Tick`.
- `Ask.Core/Services/App/InactivityLockPolicy.cs`: проверка срока по монотонному Stopwatch.
- `UI/Controls/Settings/UserInterface/UiSettingsControl.xaml(.cs)`:
  карточка после языка/темы; 0/1/2/5/10 минут, 0 = «Никогда» (default).
- `Ask.Core/Shared/DTO/Settings/UserInterfaceDto.cs`: `AutoLockMinutes`.
- `Ask.Core/Services/Config/Base/UserInterfaceConfig.cs`: `GetAutoLockMinutes` выбирает интервал
  по `RoleAuthorizationConfig.CurrentRole`; `GetParameterModel` возвращает его в `AutoLockMinutes`
  для существующего UI. `SaveProtocolModel` обновляет только поле текущей роли и копирует остальные
  интервалы из runtime-модели в сохраняемый DTO, даже если UI передал новую модель без этих полей.
  Неподдерживаемые значения нормализуются в 0.
- `Ask.DataBase.Provider/Migrations/20261006144346_AddUserInterfaceAutoLock.cs`:
  недеструктивное добавление INTEGER NOT NULL DEFAULT 0 в UserInterface.
- `DatabaseInitializationService.EnsureUserInterfaceAutoLockColumnAsync`:
  идемпотентное дополнение принятой старой схемы без истории миграций.
- `Ask.DataBase.Provider/Migrations/20261007043208_AddRoleAutoLockMinutes.cs`:
  четыре nullable INTEGER-поля в `UserInterface`: `AdministratorAutoLockMinutes`,
  `DeveloperAutoLockMinutes`, `AdjusterAutoLockMinutes`, `RootAutoLockMinutes`.
  `null` означает отсутствие индивидуальной настройки: администратор/разработчик — 5 минут,
  регулировщик/Root — 0 («Никогда»). Явно сохранённый 0 отличается от `null`.
  Старый `AutoLockMinutes` оставлен в схеме для совместимости; общий интервал больше не определяет
  таймер ролей. Остальные настройки интерфейса остаются общими. Без авторизации интервал равен 0.
  Repair-метод выше также добавляет новые поля; существующие значения сохраняются.

### Call Chains / Background Operations

```text
MainWindow.InitializeAutoLock
→ InputManager.Current.PreProcessInput (Dispatcher shell)
  → MouseEventArgs / KeyEventArgs / TextCompositionEventArgs → InactivityLockPolicy.Reset
→ DispatcherTimer.Tick (Background, раз в секунду)
  → ExecutionRunGuard.GetActivity (атомарный snapshot под SyncRoot)
  → SystemStateManager.GetIsLocked
  → проверка видимости, IsEnabled, текущей авторизации и глобального drawer
  → InactivityLockPolicy.ShouldLock
  → MainWindow.SwitchCurrentUserAsync
  → существующий поток авторизации (см. Authentication and Debug access)
  → успешное закрытие → Show/Activate → Reset
```

`ExecutionRunGuard` — общий слот `ActionExecutor.StartAsync` для программ контроля,
тестов, самоконтроля и метрологии. Слот удерживается во время паузы, ожидания,
отмены и финализации; освобождение выполняется после `ExecutionFinalizer`.
`GetActivity` возвращает IsBusy и LastReleaseTimestamp; `Release` фиксирует Stopwatch timestamp,
поэтому даже короткий процесс между двумя ticks сбрасывает срок до полного интервала.
Проверка срока запрещена при busy, блокировке системы, авторизации, отключённом/скрытом shell
и drawer, блокирующем глобальный ввод. Изменение интервала начинает новый отсчёт.
После успешного `SwitchCurrentUserAsync` отсчёт явно сбрасывается, включая ручную смену
между ролями с одинаковыми интервалами. Интервал выбирается заново на каждом tick;
startup-загрузка общей UI-модели не зависит от порядка авторизации/фоновой инициализации БД.
`GetIsControlProgramActive` не используется: это признак выбранной вкладки ПК, а не выполнения.
На Closed shell таймер останавливается и обе подписки отсоединяются.
Ручные тесты GPT из `Ask.UI/Features/ServiceTools/Gpt/Modes/{Acw,Dcw,Ir}Mode.xaml.cs`
также захватывают общий слот в `StartTestButton_Click` и освобождают его в `finally`
после измерения/ошибки. Занятый контур отклоняет повторный запуск с именем активного процесса.

### Error Flow / Configuration

Ошибка пароля сохраняет окно авторизации и скрытый shell. Крестик завершает приложение;
неуспешный переход в `SwitchCurrentUserAsync` логируется и также завершает приложение.
Бизнес-проверка пароля и выбор роли переиспользуются без изменения.
`UserInterfaceConfig → UserInterfaceSettings → UserInterfaceDtoService → AppDbContext.UserInterface`.
Ресурсы карточки/вариантов находятся в `Ask.UI/Resources/Localization/Language/Strings(.en).resx`.
Проверки: `Ask.UI.UnitTests/Services/Config/UserInterfaceAutoLockRoleTests.cs` (defaults,
изоляция ролей, явный 0, перезагрузка модели) и
`Ask.Engine.UnitTests/DataBase/UserInterfaceAutoLockStorageTests.cs` (migration, SQLite round trip,
идемпотентный repair). `UiSettingsControl.Loaded` перечитывает модель текущей роли при восстановлении вкладки.

## Offline Update Flow

### Purpose

Отдельный инструмент формирует один автономный EXE из опубликованной сборки AskMkiM
и устанавливает его на закрытом компьютере без сети и прав администратора. Подсистема
не входит в runtime основного приложения и не изменяет его composition root.

### Projects and Entry Points

- `tools/AskMkiM.Updater.Builder`: WPF-конструктор. Выбирает каталог опубликованной
  сборки, читает `build-manifest.json`, использует готовый `AskMkiM.Updater.Stub.exe`
  и создаёт автономный файл обновления.
- `tools/AskMkiM.Updater.Stub`: self-contained single-file WPF-установщик для `win-x64`.
  Читает присоединённый ZIP из собственного EXE, находит AskMkiM по сохранённому или
  стандартному пути и предлагает выбрать `AskMkiM.exe`, если установка не найдена.
- `tools/AskMkiM.Updater.Core`: общий манифест, SHA-256, безопасные пути, упаковка,
  сравнение версий, резервное копирование, замена и автоматический откат.
- `tools/AskMkiM.Updater/publish.ps1`: публикует конструктор и неизменяемую заготовку
  установщика. Операционный порядок описан в `tools/AskMkiM.Updater/README.md`.

### Package and Installation Flow

```text
published AskMkiM directory
→ UpdateBuilder: version + protected-path filter + SHA-256 manifest + ZIP
→ copy of self-contained Updater.Stub + appended ZIP/trailer
→ one AskMkiM_Update_<version>.exe
→ target selection and installed-version validation
→ bounded ZIP stream over the original EXE (no temporary ZIP)
→ compare installed bytes; verify every ZIP entry with SHA-256 while reading
→ stage changed files only on the installation volume
→ UpdateBackups/<timestamp>_<old>_to_<new>
→ verified staging extraction
→ atomic replacement of changed managed files
→ .askmkim-installed-manifest.json
→ optional start of updated AskMkiM
```

`Resources/app.db`, `Resources/role-auth.json`, `Settings`, `Archives`, `History`,
`Backup`, `Saves`, `logs`, `CrashReports` и `UpdateBackups` защищаются одинаковой
политикой при формировании и установке. База, данные ролей и `Settings` дополнительно
копируются в snapshot резервной копии. Устаревшие файлы удаляются только после
первой установки через этот механизм и только если они присутствовали в предыдущем
управляемом манифесте. Ошибка после начала замены восстанавливает программные файлы;
повреждённый пакет, совпадающая сборка, downgrade, запущенный AskMkiM и отсутствие
прав записи останавливают обновление до изменения целевого каталога.

## Solution Structure

Все production-проекты используют `net8.0-windows`. `MainWindowProgram` — единственный
основной `WinExe`; остальные перечисленные проекты — библиотеки. Тестовые проекты,
ручные harness-приложения и `MethodDependencyExplorer` в runtime-карту не входят.

| Проект | Путь | Назначение и основные namespaces | Прямые project references |
| --- | --- | --- | --- |
| `MainWindowProgram` | `MainWindow/MainWindowProgram.csproj` | WPF entry point, shell, startup, ручная композиция UI; `MainWindowProgram.*` | `Ask.Diagnostics`, `Ask.DataBase.Engine`, `Ask.Support`, `Ask.UI`, `ConsoleUI`, `Message`, `UI` |
| `UI` | `UI/UI.csproj` | Legacy WPF workspace, editor, runner, settings, protocol/file services; `UI.*` | `Ask.Core`, `Ask.DataBase.Provider`, `Ask.Engine`, `Ask.Support`, `Ask.UI`, `Message`, `Ask.Device.Runtime` |
| `Ask.UI` | `Ask.UI/Ask.UI.csproj` | Новые reusable WPF features, executor workspace и слой интеграции AvalonDock; `Ask.UI.*` | `Ask.Core`, `Ask.Engine`, `Ask.Support`, `Message`, `Ask.Device.Runtime`, `Ask.LogLib`, локальные `AvalonDock`, `AvalonDock.Serializer.Json`, `AvalonDock.Themes.Arc` |
| `Ask.Engine` | `Ask.Engine/Ask.Engine.csproj` | Parser/formatter, command execution, strategies, metrology and hardware-test algorithms; `Ask.Engine.*` | `Ask.Core`, `Ask.DataBase.Engine`, `Ask.LogLib`, `Ask.Protocol.Messages`, `Message` |
| `Ask.Core` | `Ask.Core/Ask.Core.csproj` | Shared contracts, DTO, enums, events, config state, errors, file formats; `Ask.Core.*` | `Ask.LogLib` |
| `Ask.Protocol.Messages` | `Ask.Protocol.Messages/Ask.Protocol.Messages.csproj` | Формирование, device-логирование и вывод унифицированных `ShowMessageModel`; содержит фасады и builders для executor-команд, блоков проверки, оборудования и измерений | `Ask.Core`, `Ask.LogLib`; потребители — `Ask.Device.Runtime`, `Ask.Engine` |
| `Ask.Device.Application` | `Ask.Device.Application/Ask.Device.Application.csproj` | Application adapters/decorators over raw device managers, retry and user-facing error conversion; `Ask.Device.Application.*` | `Ask.Core`, `Ask.LogLib`, `Ask.Device.Runtime`, `Ask.Device.ResponseProcessor`, `Ask.Protocol.Messages` |
| `Ask.Device.Runtime` | `Ask.Device.Runtime/Ask.Device.Runtime.csproj` | Concrete devices, low-level managers, device command generation and transports; `Ask.Device.Runtime.*` | `Ask.Core`, `Ask.Device.Communication`, `Ask.Device.Emulator`, `Ask.Device.ResponseProcessor`, `Ask.Protocol.Messages` |
| `Ask.Device.Emulator` | `Ask.Device.Emulator/Ask.Device.Emulator.csproj` | Stateful raw-protocol emulation for chassis and МКР in Idle mode and Real/Idle protocol selection; `Ask.Device.Emulator.*` | `Ask.Core` |
| `Ask.Device.Communication` | `Ask.Device.Communication/Ask.Device.Communication.csproj` | COM/TCP/UDP/USB protocol implementations; `Ask.Device.Communication.*` | `Ask.Core`, `Ask.Diagnostics`, `Ask.LogLib` |
| `Ask.Device.ResponseProcessor` | `Ask.Device.ResponseProcessor/Ask.Device.ResponseProcessor.csproj` | Модели, строгая проверка протокольных ответов и централизованная публикация сообщений МКР, УКШ, мультиметров и пробойной установки GPT | `Ask.Core` (контракты устройства/UI), `Ask.Protocol.Messages` (публикация операций и самоконтроля) |
| `Ask.DataBase.Engine` | `Ask.DataBase.Engine/Ask.DataBase.Engine.csproj` | Runtime device facade, cache, reflection factory, DTO↔device mapping; `Ask.DataBase.Engine.*` | `Ask.Core`, `Ask.Device.Application`, `Ask.DataBase.Provider` |
| `Ask.DataBase.Provider` | `Ask.DataBase.Provider/Ask.DataBase.Provider.csproj` | EF Core/SQLite context, migrations and CRUD services; `Ask.DataBase.Provider.*` | `Ask.Core`, `Ask.LogLib` |
| `Ask.Diagnostics` | `Ask.Diagnostics/Ask.Diagnostics.csproj` | Crash packages, command history, diagnostic collectors; `Ask.Diagnostics.*` | `Ask.Core` |
| `Ask.Support` | `Ask.Support/Ask.Support.csproj` | Local Kestrel help server, WPF/WebView2 help window, WPF help routing; `Ask.Support` | `Ask.Core`, `Ask.LogLib` |
| `ConsoleUI` | `ConsoleUI/ConsoleUI.csproj` | Встроенная сервисная консоль и команды; `ConsoleUI.*` | `Ask.DataBase.Engine` |
| `Message` | `Message/Message.csproj` | Кастомные WPF message boxes; `Message` | нет |
| `Ask.LogLib` | `Ask.LogLib/Ask.LogLib.csproj` | NLog facade, exception bridge and live application-log event; `Ask.LogLib` | нет |

Архитектурно значимые внешние зависимости:

- WPF, AvalonEdit, MaterialDesign/ModernWPF и AvalonDock — desktop UI/editor;
- EF Core + SQLite — локальная конфигурационная БД;
- `Microsoft.Extensions.Hosting`/DI — host в startup и help server;
- `System.IO.Ports` — COM;
- National Instruments VISA — runtime приборов;
- Microsoft.Web.WebView2 + WPF WindowChrome + Kestrel — встроенная справка;
- NLog — логи;
- YamlDotNet — YAML-related core services.

Фактическое дерево compile-time зависимостей:

```text
MainWindowProgram
├─ UI
│  ├─ Ask.Engine
│  │  ├─ Ask.DataBase.Engine
│  │  │  ├─ Ask.DataBase.Provider ── Ask.Core ── Ask.LogLib
│  │  │  └─ Ask.Device.Application
│  │  │     └─ Ask.Device.Runtime
│  │  │        ├─ Ask.Device.Communication
│  │  │        │  ├─ Ask.Diagnostics
│  │  │        │  └─ Ask.LogLib
│  │  │        ├─ Ask.Device.Emulator ── Ask.Core
│  │  │        └─ Ask.Device.ResponseProcessor
│  │  │           ├─ Ask.Core
│  │  │           └─ Ask.Protocol.Messages
│  │  ├─ Ask.Core
│  │  ├─ Ask.LogLib
│  │  ├─ Ask.Protocol.Messages
│  │  └─ Message
│  ├─ Ask.UI
│  ├─ Ask.Support
│  ├─ Ask.DataBase.Provider
│  ├─ Ask.Device.Runtime
│  └─ Message
├─ Ask.DataBase.Engine
├─ Ask.Diagnostics ── Ask.Core
├─ Ask.Support
├─ Ask.UI
├─ ConsoleUI
└─ Message

Ask.Protocol.Messages
├─ Ask.Core ── Ask.LogLib
└─ Ask.LogLib

Ask.Device.ResponseProcessor
├─ Ask.Core (контракты `IRelaySwitchModule`, `IMessageOutputService`)
└─ Ask.Protocol.Messages (централизованная публикация операций МКР;
   JSON-модели используют BCL `System.Text.Json`)
```

`Ask.Protocol.Messages` добавлен в solution как отдельная production-библиотека.
`EntryPoints/EquipmentMessages` является публичным фасадом, внутренний
`Builders/EquipmentMessageBuilder` формирует результаты операций, а
`Show/EquipmentMessagePublisher` задаёт политику device log и делегирует вывод общему
`Show/MessagePublisher`. Фасад сохраняет метаданные исходного места вызова, а общий publisher передаёт в экранный протокол
собственный источник и исходный метод в формате `PublishAsync (вызван из File.cs → Method, строка N)`.
`Ask.Device.Runtime.Function.Base.Connected.Transport` уже использует новый фасад для подключения,
отключения, инициализации и сброса. `ExecutorMessageBuilder` удалён: его методы распределены между
`CommandMessages`, `ExecutionMessages`, `EquipmentMessages`, `MeasurementMessages` и `SelfTestMessages`. Допустимые диапазоны
значений независимо от вызывающей подсистемы публикуются через `RangeMessages`.
`DeviceMessageBuilder` удалён из `Ask.Device.Runtime`: 104 оставшихся вызова device-результатов из
`Ask.Device.Runtime` и `Ask.Device.Application` переведены на
`DeviceMessages.PublishOperationResultAsync`. Формат, статус, отступ, признак device-сообщения
и step-checkpoint формируются внутри `Ask.Protocol.Messages`; условия видимости по
`DeviceDisplayConfig` остаются в существующих adapters/managers.

Все реализации в `Ask.Device.Runtime/Function/*/SelfCheck/` публикуют экранные сообщения через
`SelfTestMessages → SelfTestMessageBuilder → SelfTestMessagePublisher → MessagePublisher → IMessageOutputService`.
В самих SelfCheck-классах остаются управление оборудованием, вычисление результата и регистрация аппаратных ошибок;
`ShowMessageModel` и прямые вызовы `ShowMessageAsync` в этом потоке отсутствуют.

`Directory.Build.props` направляет обычные результаты сборки в
`Bin/<MSBuildProjectName>/` от корня repository через `MSBuildThisFileDirectory`,
одинаково для сборки solution/Visual Studio и отдельного проекта через dotnet.
Не привязывать этот путь к `SolutionDir`: при отдельной сборке он не задан,
что создаёт второй output внутри проекта и оставляет IDE старые копии зависимостей.
`MainWindow/MainWindowProgram.csproj` переопределяет output path
на `D:\AskMkiM\Bin\` и содержит publish/copy targets.

`MainWindowProgram.csproj` задаёт `AssemblyName=AskMkiM`: основной исполняемый
файл — `AskMkiM.exe`, сборка — `AskMkiM.dll`. `RootNamespace=MainWindowProgram`
сохраняет существующие namespaces и имена WPF-типов. Абсолютные component URI
ресурсов основной сборки используют `/AskMkiM;component/...`; ярлыки и запуск
в `Installer/Setup.iss` указывают на `AskMkiM.exe`. Имя проекта остаётся
`MainWindowProgram`, поэтому условия build identity в `Directory.Build.targets`
и пути, основанные на `MSBuildProjectName`, сохраняются.

## Repository Structure

```text
AskMkiM/
├─ MainWindow/                 основной WPF exe и composition root
│  ├─ Init/                    startup, DB warm-up, roles, single-instance
│  ├─ Engine/                  shell composition and lifecycle
│  ├─ Services/                menu/use-case orchestration
│  ├─ ViewModels/              menu-level ViewModels
│  └─ Events/                  subscriptions between core events and shell
├─ UI/                         legacy WPF workspace/editor/settings
│  ├─ Components/              MultiEditorControl and workspace managers
│  ├─ Controls/                runner, settings, editor, device panels
│  └─ Services/                files, tabs, translation, protocol viewer
├─ Ask.UI/
│  ├─ Controls/ProtocolNew/    ProtocolUI facade/control
│  ├─ Controls/ExecutorControls/
│  ├─ Features/ProtocolNew/    execution lifecycle and protocol feature
│  ├─ Features/Archive/        APK/APKW archive workflows
│  ├─ Features/Notifications/
│  └─ Features/RoleManagement/
├─ Ask.Engine/
│  ├─ ControlCommandAnalyser/  parsing, formatting, post-analysis
│  ├─ ControlCommandExecutor/  execution manager, executors, strategies
│  └─ Tests/                   production metrology/self-control algorithms
├─ Ask.Core/
│  ├─ Shared/Interfaces/       device, UI and execution contracts
│  ├─ Shared/DTO/              persisted and cross-layer data
│  ├─ Services/Config/         runtime settings state
│  ├─ Services/EventCore/      in-process event bus
│  ├─ Services/Errors/         typed errors/warnings/factories
│  ├─ Services/FileFormats/    PK/OPK/APK/APKW and format helpers
│  └─ Services/Protocols/      history protocol persistence
├─ Ask.Protocol.Messages/      унифицированное формирование, логирование и отображение сообщений
│  ├─ EntryPoints/             публичные фасады групп сообщений
│  ├─ Builders/                внутреннее формирование `ShowMessageModel`
│  ├─ Models/                  контракты накопленных результатов и пределов измерений
│  ├─ Extensions/              интеграция результатов сообщений с `ProtocolModel`
│  └─ Show/                    категорийная политика и общий вывод в экранный протокол
├─ Ask.Device.ResponseProcessor/ контракты ответов оборудования
│  └─ ModuleRelayControl/
│     ├─ ResponseModels/        модели всех JSON-форм, возвращаемых прошивкой МКР
│     └─ ResponseProcessing/    публичная статическая точка входа обработки ответов МКР
│        └─ Checkers/           отдельные internal-проверки форм ответов
├─ Ask.Device.Application/     adapters and application composition
├─ Ask.Device.Runtime/         device classes and raw function managers
├─ Ask.Device.Emulator/        stateful chassis and МКР protocol emulation for Idle mode
├─ Ask.Device.Communication/   wire protocols
├─ Ask.DataBase.Engine/        runtime device/data facade
├─ Ask.DataBase.Provider/      EF Core/SQLite provider
├─ Ask.Diagnostics/            crash package feature
├─ Ask.Support/                help server and packaged AppHelp
├─ ConsoleUI/, Message/, Ask.LogLib/
├─ docs/                       maintained documentation and this map
├─ Ask.Device.Emulator.UnitTests/ protocol-level tests for chassis, МКР, УКШ,
│                                multimeter, ППУ and Real/Idle routing
└─ Ask.*.UnitTests/            other automated tests, excluded from runtime map
```

`NewCore/`, `DataBaseConfigruration/`, `Ask.Diagnostics.Video/` have no active
`.csproj` in the solution. Они не считаются production-сборками. `TestConsole/`,
`TestWPF/`, `TestManyWindows/`, `TestArchive/` и `MethodDependencyExplorer/` —
test/manual/tooling projects.

## Entry Points

### Application startup flow

`MainWindow/App.xaml.cs: App` — WPF application class. Фактическая цепочка:

```text
App static constructor
→ Environment.GetCommandLineArgs()
→ SingleInstanceManager.CheckOrSignal(args)
  → mutex + NamedPipe client/server
  → второй процесс передаёт ACTIVATE/OPENFILE и завершается

App.OnStartup()
→ RegisterGlobalExceptionHandlers()
→ FileAssociationRegistrar.RegisterCurrentUserAssociations()
→ ApplicationClockService.Start()
→ Task.Run(PreStartupInitializer.Initialize)
→ await RoleLoginWindowManager.ShowAsync/WaitForAuthenticationAsync
→ RoleApplicationConfigurator.Apply(role)
→ await startup initialization
→ InitializeTheme()
→ new MainWindow()
  → InitializeComponent()
  → AppServices.Build(this)
  → GuiInitializer.Apply(this)
→ MainWindow.InitializeAsync()
  → ApplicationLifecycleManager.Initialize()
  → CommandLineParser.ProcessCommandLineArgs()
  → ApplicationInitializer.SubscribeToMessageEvents()
  → HotkeyBinderManager.AttachAllHotkeys()
→ RoleLoginWindowManager.CloseAsync()
→ show main window
→ ApplicationActivator.FlushPendingFileRequests()
```

### Authentication and Debug access flow

`MainWindow/RoleLoginWindow.xaml` — окно 800×600 по центру экрана: приветствие слева,
выпадающий выбор с подписью «Пользователь» и пароль справа; при открытии выбран Администратор.
Механизм авторизации по RoleType не меняется. Loaded параллельно запускает LoadRolesAsync
и UpdateWelcomeDescriptionAsync → Task.Run → CalendarNoteService.LoadPending для даты
ApplicationClockService.CurrentDateTime.Date. Если есть невыполненные дела, приветствие
показывает «На сегодня запланирована/запланированы/запланировано N задача/задачи/задач»
и приглашение выбрать пользователя и войти. При нуле сохраняется обычное приветствие.
Описание сохраняется в _welcomeDescription для возврата после ошибки startup; завершение
загрузки заметок не перезаписывает экран загрузки. Ошибка хранилища логируется и не
блокирует авторизацию, стандартное приветствие остаётся.
Левая панель использует встроенную гарнитуру Manrope (Regular/SemiBold) из
`Ask.UI/Resources/Assets/Fonts/Manrope/`, ресурс `Manrope` в
`Ask.UI/Resources/Assets/Fonts/Font.xaml`; там же определены ключи Winston для остальных UI.
`Ask.UI/Ask.UI.csproj` включает все TTF из `Resources/Assets/Fonts/` как WPF Resource
и копирует `Manrope/OFL.txt` в output/publish. `UI/Style.xaml` и окно входа
подключают общий словарь из сборки `Ask.UI`.
`WindowStyle=None`: собственная верхняя область
перемещения вызывает `TitleBar_MouseLeftButtonDown → DragMove`; кнопка с `WindowCloseIcon`
использует прежний `CancelButton_Click` и отключается во время загрузки приложения.
`WindowChrome` задаёт радиус углов 12, `GlassFrameThickness=0`, `CaptionHeight=0`
и `ResizeBorderThickness=0`; окно сохраняет непрозрачный фон без `AllowsTransparency`.
`RolesComboBox` объединяет выбор роли и прежнее поле логина; ввод логина удалён.
Локальный `LoginRoleComboBoxStyle` содержит `PART_EditableTextBox` (readonly для root)
и `PART_Popup`; `TextSearch.TextPath=DisplayText` сохраняет подписи ролей вместе
с `ItemTemplate`, `LoginRoleItemStyle` выделяет выбранный пункт и показывает галочку.
Поле пароля объединяет `PasswordBox`/`VisiblePasswordTextBox` и кнопку раскрытия
в `PasswordFieldContainer`; скрытый/открытый ввод синхронизируется прежними обработчиками.
`UpdatePasswordVisibility` переключает `EyeOpenedIcon`/`EyeClosedIcon` и доступное имя кнопки.
`EyeClosedIcon` адаптирует Semi.Avalonia `SemiIconEyeClosedSolid`; MIT-лицензия в
`Ask.UI/Shared/Components/Icons/Semi.Avalonia.LICENSE.txt` копируется в output/publish.
`SetStatus(message, isPasswordError)` задаёт цвет сообщения и `PasswordFieldContainer.Tag`;
неверный пароль обычной роли и root включает контур ошибки, редактирование очищает его.
`UpdateCapsLockWarning` показывает `CapsLockWarningBorder` рядом с подписью пароля
по `Keyboard.IsKeyToggled(Key.CapsLock)` независимо от фокуса; выключенное состояние
использует `Visibility.Hidden`, чтобы форма не смещалась. Состояние обновляется
при открытии, работе с паролем и через существующий `_keyboardLayoutTimer` (250 мс).
Скрытый root по Alt+R отображается в этом же поле, не входит в обычный список ролей.
`RoleCredentialModel.Login` и файловая модель `RoleCredentialFileService.RoleCredentialFileModel`
сохраняют логин в `Resources/role-auth.json` относительно каталога приложения.
`RoleCredentialFileService.AuthorizeAsync(RoleType, string password)` проверяет пароль выбранной
роли через PBKDF2; сохранённое поле `Login` оставлено для совместимости JSON и не участвует во входе.
Нормализация старого JSON без `Login` добавляет `admin`/`adjuster`/`developer`/`root`,
сохраняя существующие хэши и соли паролей. После входа то же окно показывает загрузку,
а `RoleLoginWindowManager` сохраняет прежний жизненный цикл окна на отдельном STA-потоке.
Первичное открытие через `App.OnStartup → await ShowAsync() → StartWindow` не блокирует
главный Dispatcher: продолжение после `windowStarted.Task` возвращается на него.
Синхронное ожидание этой задачи на главном UI-потоке приводит к deadlock до обработки
результата авторизации (окно входа остаётся на «Подготовка приложения...»).

Загрузка оформлена локальным `LoadingCircuitAnimation` в `MainWindow/RoleLoginWindow.xaml`:
циклический импульс проходит через три узла. Это индикатор ожидания, а фактический этап
приходит через `UpdateLoadingStatus`; при `FailStartupLoading` возвращается форма входа.

Завершение успешного входа проходит через:
`App.OnStartup → скрытый MainWindow → MainWindow.InitializeAsync
→ RoleLoginWindowManager.CloseAsync → Dispatcher.InvokeAsync(CompleteStartupLoading)
→ RoleLoginWindow.Close → MainWindow.Show`. До успешного закрытия авторизации
главное окно не показывается. `ApplicationActivator` блокирует ACTIVATE/OPENFILE
при `RoleLoginWindowManager.IsAuthenticationActive`; отложенные файлы открываются после входа.
Storyboard загрузки снимается при возврате формы после ошибки и при закрытии окна.

Debug-доступ не является параметром запуска или независимо изменяемым состоянием.
Единственный источник истины — фактически авторизованная текущая роль:

```text
RoleLoginWindow authenticates RoleCredentialModel successfully
→ RoleApplicationConfigurator.Apply(role)
→ RoleAuthorizationConfig.SetCurrentRole(role.Role, role.DisplayName)
→ DebugAccessConfig.IsDebugEnabled
  → true only for RoleType.Root
  → false for every other role and for CurrentRole == null
→ DebugAccessConfig.NotifyCurrentRoleChanged(previousState)
→ SystemStateEventAdapter.RaiseDebugRightsChanged(newState), только если bool изменился
→ EventAggregator.Publish<SystemStateEvents.DebugRightsChanged>
→ уже открытые UI.Controls.ErrorList.ErrorListControl /
   Ask.UI.Controls.ErrorList.ErrorListControl обновляют видимость DEBUG-колонки
```

При смене пользователя главное окно передаётся в `RoleLoginWindowManager.ShowAsync` как owner.
Ожидание открытия асинхронно, чтобы основной Dispatcher продолжал обрабатывать системные сообщения.
Manager сначала вызывает штатный WPF `owner.Hide()`, получает native handle
через `WindowInteropHelper` и блокирует окно
владельца через `EnableWindow(false)` до успешного закрытия окна входа; исходно отключённый owner
не включается. `MainWindow.SwitchCurrentUserAsync` также временно отключает WPF `IsEnabled`
и восстанавливает прежнее значение в `finally`. `InputManager_PreProcessInput` отменяет ввод
основного Dispatcher во время смены пользователя, включая глобальные горячие клавиши.
`SwitchCurrentUserAsync` сохраняет исходный `Window.Effect`, применяет `BlurEffect` с радиусом 8
перед открытием окна входа и восстанавливает исходный эффект в `finally`. Окно входа
на отдельном Dispatcher не размывается. Первичный запуск без owner использует тот же флаг авторизации.
`MainWindow/Init/WindowOpacityTransition.cs` задаёт переходы Opacity за 180 мс
с QuadraticEase: ShowAsync показывает окно с Opacity=0 и доводит её до 1;
HideAsync сначала доводит Opacity до 0, затем вызывает штатный Hide и восстанавливает
базовую Opacity=1. Completed/Closed снимают подписки и clock; крестик во время
анимации завершает ожидающую задачу. StartWindow отключает owner до fade-out
и открывает авторизацию только после Hide; Loaded завершается после fade-in.
CloseAsync делает fade-out авторизации на её Dispatcher и затем закрывает окно;
крестик во время перехода остаётся отменой без показа shell. После CloseAsync
App.OnStartup / SwitchCurrentUserAsync вызывают ShowAsync главного окна;
флаг смены пользователя удерживается до окончания появления.
`ClosedByUser` публикуется на Dispatcher приложения; при повторном входе shell завершает приложение.
`IsClosedByUser` не даёт позднему `CloseAsync` показать основное окно после крестика.
Только успешный `SwitchCurrentUserAsync` вызывает `Show/Activate`; ошибка перехода завершает приложение.

Смена пользователя без перезапуска проходит через
`MainWindow.SwitchCurrentUserAsync → RoleLoginWindowManager → успешная аутентификация
→ RoleApplicationConfigurator.Apply`. Неуспешная попытка не вызывает `Apply` и не
изменяет текущую роль или Debug-доступ. `RoleAuthorizationConfig.Clear()` при
отсутствии/завершении сессии пересчитывает доступ и публикует выключение после `root`.

Production consumers читают только `DebugAccessConfig.IsDebugEnabled`:

- `Ask.UI/Features/ProtocolNew/Protocol/ProtocolEntryOutputService.cs` добавляет
  source file/member/line в запись протокола;
- `UI/Controls/ErrorList/ErrorListControl.xaml.cs` и
  `Ask.UI/Controls/ErrorList/ErrorListControl.xaml.cs` задают начальную видимость
  DEBUG-колонки и реактивно обновляют её по событию.

`CommandLineParser` по-прежнему обрабатывает файловые пути и совместимый no-op
switch `admin`; аргумент `debug` не распознаётся и не влияет на доступ. Отдельной
консольной команды изменения Debug-состояния нет.

### Database startup flow

```text
PreStartupInitializer.Initialize()
→ MainWindow.Init.DatabaseInitializer.InitializeAsync()
→ DatabaseEngineInitializer.InitializeAsync()
→ DatabaseInitializationService.InitializeAsync()
  → DbPathResolver.Resolve()
  → SQLite integrity_check
  → migrate / adopt schema only when migration history is absent / EnsureCreated fallback
  → compatibility columns
  → default settings rows + hotkeys
→ WarmUpDeviceCachesAsync()
  → DeviceRuntime.ClearCache()
  → all eight static device facades GetAllAsync()
→ ProtocolSettings/ExecutionSettings/UserInterfaceSettings/DeviceDisplaySettings.GetAsync()
→ populate ProtocolConfig/ExecutionConfig/UserInterfaceConfig/DeviceDisplayConfig
→ subscribe config Save* events back to DB services
```

Затем `PreStartupInitializer` вызывает `InitializeAppHost()` и
`HelpServer.EnsureStarted()`. Ошибка инициализации БД распространяется в startup flow:
DI host, кэши устройств, настройки и главное окно не загружаются с неполной схемой.

## Dependency Injection

В проекте гибридная композиция: часть graph создаётся `Microsoft.Extensions.DI`,
часть — вручную через `new`, статические facades и `ServiceLocator`.

### Host chain

```text
PreStartupInitializer.InitializeAppHost()
→ Host.CreateDefaultBuilder()
→ ConfigureServices(...)
→ Build()
→ ServiceLocator.Initialize(AppHost)
→ AppHost.StartAsync()
```

Ключевые регистрации:

| Interface/service | Implementation/factory | Lifetime | Registration |
| --- | --- | --- | --- |
| `Dispatcher` | `Application.Current.Dispatcher` factory | Singleton | `PreStartupInitializer.InitializeAppHost` |
| `MetrologyControlFactory` | self | Singleton | там же |
| `ApplicationAutoConfigurationService` | self | Singleton | там же |
| `IRelaySwitchModuleConfigurationValidator` | `RelaySwitchModuleConfigurationValidator` | Singleton | там же |
| `ModuleRelayControlWindow` | self | Transient | там же |
| `IArchivePermissionService` | `RoleArchivePermissionService` | Singleton | там же |
| `IArchiveIntegrityService` | `ArchiveIntegrityService` | Singleton | там же |
| `IArchiveOperationLogger` | `ArchiveOperationLogger` | Singleton | там же |
| `IArchiveOperationService` | `ArchiveOperationService` | Singleton | там же |
| `ICrashPackageLogSink` | `DelegateCrashPackageLogSink` factory | Singleton | `AddCrashDiagnostics` |
| `ICommandHistoryService` | `CommandHistoryService` | Singleton | `AddCrashDiagnostics` |
| `IHostedService` | `CommandHistoryBridgeHostedService` | Hosted singleton | `AddCrashDiagnostics` |
| `ICrashPackageService` | `CrashPackageService` | Singleton | `AddCrashDiagnostics` |
| `IExceptionDiagnosticReporter` | `ExceptionDiagnosticReporter` | Singleton | `AddCrashDiagnostics` |
| `ICrashDataCollector` | 9 collector implementations | Singleton, multiple | `AddCrashDiagnostics` |
| `IDiagnosticStateProvider` | delegate provider `"Application"` | Singleton | `AddDiagnosticStateProvider` |
| `IDiagnosticConfigProvider` | delegate provider `"AppSettings"` | Singleton | `AddDiagnosticConfigProvider` |

`RegisterMetrologyControls()` сканирует загруженные assemblies, выбирает concrete
`UserControl` с `MetrologyModeAttribute` и регистрирует каждый как Transient.
`MetrologyControlFactory` повторяет discovery, строит `MetrologyType → Type/title`
и создаёт control через `GetRequiredService`.

### Manual composition

`MainWindow.Engine.AppServices.Build(window)` вручную создаёт:

```text
MultiWindowService
→ MainWindow.Services.FileService
→ MetrologyService через ActivatorUtilities + ServiceLocator
→ AdminServices / TestService / SettingsService / WindowService
→ SelfTestServices / TranslationServices (с `IExceptionDiagnosticReporter` из DI) / RunServices
→ MainWindowViewModel и дочерние menu ViewModels
```

`UI.Components.MultiEditorMethods.FileManager` вручную создаёт workspace graph:
`ContainerService`, `ProtocolService`, `ControlManagerService`, `DockItemService`,
`FolderService`, `RunControlService`, `TextEditorService`, `TranslationService`,
`UI.Services.FileManager.FileService`.

Device/data services также не зарегистрированы в DI: `DeviceRuntime` держит
singleton-like `new DeviceEngine()`, а тот создаёт cache и DTO services в
конструкторе. Это важный hidden composition path.

## Dependency Map

Фактические runtime-роли:

```text
MainWindowProgram (startup + shell composition)
↓
UI + Ask.UI (workspace, controls, execution/protocol facade)
↓
Ask.Engine (translation and algorithms)
↓
Ask.Core contracts/config/events
↓                         ↘
Ask.DataBase.Engine        Ask.Device.Application
↓                         ↓
Ask.DataBase.Provider      Ask.Device.Runtime
                          ↓
                          Ask.Device.Communication
                          ↓
                          COM / TCP / UDP / USB / VISA
```

Зависимости не образуют строгую clean architecture: UI знает Provider и Runtime,
Engine знает DB Engine и Message, Core содержит WPF/config/application concerns.
При изменении ориентироваться на существующие seams, а не на целевую схему.

Идентификация сборки проходит поперёк runtime-слоёв: `Directory.Build.targets` перед
генерацией `AssemblyInfo` проекта `MainWindowProgram` встраивает UTC timestamp,
полный/короткий Git commit, признак dirty, единый `BuildIdentity` и двадцать последних
коммитов (`hash`, дата, subject) в entry assembly. Исполняемый Git сначала разрешается
из `HKLM\SOFTWARE\GitForWindows\InstallPath`, затем ищется в `PATH`; при отсутствии
Git сборка сохраняет резервные значения метаданных, не записывая текст ошибки команды
в версию или историю.
Для `MainWindowProgram` отключён Visual Studio Fast Up-to-date Check: Git HEAD и
состояние working tree находятся вне стандартного MSBuild input graph, поэтому без
этого после checkout/merge IDE могла запустить старый EXE без обновления AssemblyInfo.
`Ask.Core.Services.App.ApplicationBuildInfo` читает атрибуты entry assembly, предоставляет
дату и точное время сборки в UTC для окна сведений о сборке и
добавляет путь, время изменения, SHA-256 EXE и MVID. Это единственный runtime-источник
версии для UI, стартового лога, протоколов и `Ask.Diagnostics`.

На пустом рабочем пространстве `EmptyWorkspaceView.VersionText_MouseLeftButtonDown`
только для роли `Root` по двойному нажатию на строку версии открывает размещённое в
`Ask.UI` окно `BuildHistoryWindow`. Окно показывает
идентификатор и ревизию текущей сборки, встроенный на момент компиляции список коммитов
и позволяет скопировать эти сведения; установленному приложению не требуются Git или
исходный репозиторий.

## Subsystems

### Translation and command language

#### Purpose

Преобразует `.pk/.pkw/.acs` в список `BaseCommandModel`, форматированный `.opkw`
текст, ошибки, warnings и mapping исходных/форматированных строк.

#### Entry Points

`MainWindow.Services.TranslationServices` из `TranslationViewModel`; для запуска
она создаёт/обновляет `TranslatorItem`, затем передаёт модели в `RunControl`.

#### Key Interfaces and implementations

- `ICommandParser` → concrete parsers в `ControlCommandAnalyser/Parser/`;
- `ICommandFormatter` → formatters в `Formatter/`;
- `ICommandBody` → body builders в `ComandBody/`.

`CommandTranslationManager` находит все три группы через reflection в assembly.

#### Translation flow

```text
TranslationViewModel command
→ TranslationServices.BuildAsync/CreateNewTranslator/EditExistingTranslator
→ BuildTranslationAsync (background parse)
→ CommandTranslationManager.ParseAllAndDisplay/ParseAll
→ PreprocessText.PreprocessTextAndExtractComments
→ command block splitting
→ matching ICommandParser.Parse
→ CheckVshModel
→ ExplicitBusPointsValidator.Resolve → CkCommandValidator.ValidateVshCompatibility
→ CommandPostAnalyzer.Analyze
→ matching ICommandFormatter
→ source/formatted line mapping
→ TranslatorItem.ApplyTranslationModels
→ ErrorList + left/right AvalonEdit editors
```

`PreprocessText` разбирает вложенные `{…}` и `/*…*/` общим стеком до
разделения текста на команды; `//` внутри блока скрывает разделители до конца
строки. `CommentsParser.ParseComments` использует тот же препроцессор при
прямом вызове парсеров команд, сохраняя текст комментариев и индексы строк.

Оба WPF-редактора (`UI` и `Ask.UI`) используют
`Ask.Core/Services/Translator/ProgramCommentRanges.cs` для диапазонов вложенных
комментариев. `BracesCommentColorizer` применяется после XSHD-подсветки также
к результату трансляции; `OpkwFoldingStrategy` маскирует эти диапазоны с
сохранением offsets перед поиском заголовков, поэтому команды внутри
комментария не создают маркеры сворачивания.
Мнемоника `ВИ` включена в светлые и тёмные схемы `MKI_PK`, `MKI_OPKW` и
`MKI_PROTOCOL`; в `MKI_OPKW` она также завершает многострочный блок текста сообщения.

Диагностика исходника при вводе использует те же `ICommandParser`,
`ExplicitBusPointsValidator`, `CkCommandValidator` и `CommandPostAnalyzer` через `CommandTranslationManager.AnalyzeSource`:

```text
TextEditorUI (UI / Ask.UI), новый документ или PK/PKW
→ LiveDiagnosticsController: Loaded / TextChanged / DocumentChanged
→ 400 мс debounce → immutable CreateSnapshot на UI-потоке → Task.Run + общий SemaphoreSlim
→ материализация snapshot.Text на worker
→ AnalyzeSource → CommandsModel.BeginAnalysisScope (AsyncLocal)
→ ParseAll без progress-событий, проверка неявной ВШ и связей команд
→ SourceDiagnostic[] с UTF-16 offset/length в исходном снимке
→ DiagnosticSnapshot.Create на worker: индекс сообщений + объединённые диапазоны ошибок/предупреждений
→ актуальность документа/запроса → DiagnosticUnderlineRenderer + DiagnosticHoverPopup
```

Ошибки шин `ВИ` сохраняют исходные токены положительной и отрицательной шин.
Проверка совместимости с `ВШ` передаёт их объединённый `SourceFragment`, поэтому
редактор подчёркивает точную пару вида `+A2,-B2`, а не всю команду или мнемонику.

Для диагностики времени (#1255, `TimeDiagnosticLocator` в
`Ask.Engine/ControlCommandAnalyser/Parser/Common/Helpers/TimeDiagnosticLocator.cs`)
`CommandTranslationManager.ParseSourceCommand` после парсера привязывает уже
существующие ошибки к исходному операнду в заголовке до первого `*`.
Локатор ограничен ПТ/ОТ, СИ/ПИ, ПР/КС/ЭТ/ПЭ и не создаёт ошибок либо значений
времени. `TimeParser.FindTimeToken` находит фактически извлечённый токен,
а перегрузка `PiSiSplitter.SplitSiFromPiStrict(..., out piOffset)` сохраняет
границу второй стадии в исходных по ширине символов координатах; ошибки двух
стадий рассматриваются раздельно. Для диапазона выбирается разобранный операнд
(включая целую ошибочную запись при частичном разборе); для GEN009 — подходящий
неизвлечённый операнд, с учётом повторов, знаков, десятичных разделителей и
алиасов. Лишнее время в вариантах напряжения рассматривается внутри внешней ПИ.
Неподходящие единицы других параметров, смешанные остатки и неуверенные
совпадения оставляются общему resolver; существующий SourceSelection не заменяется.

```text
ParseSourceCommand → TimeDiagnosticLocator.Attach → ErrorItem.SourceSelection
(IssueSelectionHint: начало и длина в одной compacted source line)
→ remap SourceLineNumber через sourceLineNumbers, колонок через sourceColumns
→ MapDiagnostics: IssueSelectionHintResolver.TryResolveSourceSelection
→ SourceDiagnostic (UTF-16 offset/length) → DiagnosticUnderlineRenderer
```

Remap восстанавливает физическую строку и колонки после устранения пустых
строк и комментариев; если точный диапазон не удалось указать в одной строке
или он выходит за границы, остаётся штатное сопоставление SourceFragment через
resolver в пределах команды. В обоих `TextEditorUI.xaml.cs` точный
SourceSelection используется также при переходе к диагностике в исходнике;
для форматированной строки OPKW сохраняется её отдельный механизм поиска.

Фоновый анализ не форматирует текст и не заменяет модели обычной трансляции.
`CommandsModel` перенаправляет обращения старых парсеров в локальную коллекцию
только внутри analysis scope; вне scope сохраняется общая коллекция трансляции.
`RmCommandParser` в этом scope читает конфигурацию, но не публикует
`LegacyCompatibilityMapper`; кэш `KeysHelper` допускает конкурентные обращения.
Неявная ВШ при фоновом анализе без явных шинных операндов содержит тип шин без
материализации устройств; для ПТ/ОТ, СК со списком и ВИ с парой шин
`HasExplicitBusOperands` требует снимок конфигурации и для автоматически добавленной ВШ.
Предупреждение о неявной ВШ привязывается к исходной РМ. Явные команды проверяются
штатными парсерами с чтением конфигурации оборудования. При ошибке отдельного парсера
анализ помечает проверку команды как незавершённую и продолжает последующие команды.
Обычная трансляция сохраняет остановку при критической структурной ошибке РМ/ВШ;
`DiscardUnresolvedPoints` удаляет неразрешённые адреса ПТ/ОТ и добавляет диагностику,
чтобы не отображать логический адрес как физический.

Обычные операнды ВШ разбираются целиком (Д3, § 3.3.1, с. 28–29): явные номера проверяются по спискам шасси и стоек, без номера используются первое шасси и настроенные стойки. Некорректный синтаксис не разворачивается в выбор всех стоек; явный КШ не поддерживается. Исторический ведущий ключ Д принимается перед операндами без изменения модели.

#### Command time contract

#1255 / #584: числовое значение `IHasTime.Time` — секунды; представление
`TimeSource` хранится отдельно и не используется для повторного расчёта.
Контракт относится только к командам с поддержкой времени.

```text
TimeParser.ParseTime (число + единица, до блока *...*, вне скобок)
→ TimeManager.GetTime (CommonParameterParser.ParseToDouble, мс / 1000)
→ TimeProcessor<TModel> (Time в секундах, TimeSource — исходная запись)
→ проверка диапазона в секундах
→ TimeFormatter / CommandBodyBuilder и исполнитель
```

Поддерживаются секунды `с/c` и миллисекунды `мс/мc/ms`, без учёта регистра,
дробь с точкой или запятой и пробел между числом и единицей.
`Time<...>()` включён только в pipelines ПТ, ОТ, СИ и ПИ и извлекает время до
алгоритмических ключей. `KeyParser` не интерпретирует единицу распознанной
числовой выдержки как отдельный ключ С, в том числе при запрещённом времени.

| Команда | Диапазон Time (секунды, включительно) | Если время не задано |
| --- | --- | --- |
| ПТ / ОТ | 0,005–99,99 (5–99990 мс) | null; без точек и без времени — ошибка пустого тела |
| СИ | 1–100 | 5 с |
| ПИ (стадия электрической прочности) | 1–600 | 1 с |

У ПТ и ОТ проверка `TimeManager.IsValidPointCommandTime` выполняется в парсере
после извлечения времени; и старое представление точек, и явные шинные
операнды имеют одинаковый контракт. Исполнители ПТ/ОТ получают секунды и
передают их в `TimeSpan.FromSeconds` и `DelayWithPauseAsync` без учёта суффикса.

`PiSiSplitter.PreNormalize/SplitSiFromPiStrict` разделяют параметры вложенной
СИ и внешней ПИ до запуска их собственных pipelines; десятичная запятая не
превращается в разделитель полей, распознаваемые алиасы единиц сохраняются.
Каждая стадия получает собственное Time/TimeSource, диапазон и умолчание;
варианты напряжения в скобках и блок точек не являются временем стадии.
В OPKW для СИ/ПИ и сводке протокола ПИ время показывается в секундах
(`TimeManager.DisplayTime`, `MeasurementSourceValueFormatter.FormatCompact`);
для ПТ/ОТ отображается исходная единица. `PiCommandBodyBuilder` восстанавливает
границу стадий, их ключи и исходное написание числа и единицы выдержки для
форматирования PK/PKW, а не повторно пересчитывает Time.

В ПР, КС, ЭТ и ПЭ задание времени не поддерживается; числовая выдержка
остаётся диагностическим остатком в `UnparsedParametersManager`. Модели ПР/ЭТ
сохраняют интерфейс IHasTime, но pipeline не извлекает в них выдержку.
`PeCommandParser` при преобразовании ПЭ → ПР сохраняет исходные строки и
переадресует существующую диагностику времени только при наличии
time-like остатка и в исходной ПЭ, и в преобразованной ПР
(`TimeParser.IsPotentialTimeOperand`, не парсер допустимого времени);
не переносит все ошибки исходной ПЭ и сохраняет прежнее поведение нетайминговых
параметров. `SourceFragment` сохраняет диагностический текст. Точное выделение
исходного операнда определяется `SourceSelection`, а не нормализованным `Time`
(см. поток диагностики выше).

`CommandTranslationManager.BuildFormattedSourceText` использует
`PreserveInvalidTimeCommandSource` только для перечисленных восьми типов моделей:
при GEN009 либо ошибке диапазона ПТ/ОТ, включая вложенную СИ в ПИ, сохраняются
исходные строки. Для преобразованной ПЭ проверяется time-like остаток GEN009,
а не любые ошибки ПР. Некорректные формы (отрицательное число, двойной
разделитель, отсутствие числа или единицы) не становятся допустимыми
после форматирования; само распознавание корректной выдержки их не принимает.
Остальные команды, в частности ИЕ и НЭ, не получают эту ветвь форматирования.

Основные регрессионные сценарии контракта находятся в
`Ask.Engine.UnitTests/ControlCommandAnalyser/CommandTimeUnitsTests.cs`,
`Ask.Engine.UnitTests/ControlCommandAnalyser/CommandTimeDiagnosticSpanTests.cs`
(точные диапазоны до/после форматирования, одинаковые значения на двух
стадиях, повторы, продолжения строк LF/CRLF и комментарии, ошибочные остатки
и отсутствие нового подчёркивания у допустимой выдержки),
`Ask.Engine.UnitTests/ControlCommandAnalyser/Parser/Vsh/ExplicitBusTranslationTests.cs`,
`Ask.Engine.UnitTests/ControlCommandExecutor/Executors/VshCommandExecutorTests.cs` и
`Ask.Engine.UnitTests/ControlCommandExecutor/Executors/PiCommandExecutorTests.cs`.
Отдельные поля и диагностические эталоны APKTT описаны в разделе форматов
ниже. Это программный контракт; точность физической выдержки на реальной
аппаратуре не выводится из программных тестов.

#### Explicit bus translation

`BusStructureParser` и общий для транслятора/исполнителя `VshBusAssignment` используют
снимок `BusInventory`: в каждой стойке (для самостоятельного шасси — номер шасси)
начало рабочего места — минимальный реальный номер МКР из последней РМ. Модули
от этой границы упорядочиваются по номеру, затем шасси и группируются по 1/2/3/4
для 2Ш/4Ш/6Ш/8Ш; каждому назначается одна пара AB1…AB4 соответственно позиции.
Сохраняются только группы со ссылками РМ, включая их вспомогательные модули;
невостребованные группы не влияют на проверки. РМ адресует ведущий модуль группы:
VSH005 — неподдерживаемая назначенная пара (`BusType`), VSH006 — вспомогательный
модуль в РМ, VSH007 — неполная используемая группа. `VshCommandModel.ModuleAssignments`
хранит стойку, реальное шасси/номер модуля, пару, legacy-адрес и число точек;
`WorkplaceStarts` — границы групп, `ChassisStands` — соответствие шасси стойкам
по полной конфигурации. `HasModuleInventory` отличает пустой рабочий снимок от
старого изолированного тестового профиля, в котором конфигурация не читается.

```text
PtCommandParser / OtCommandParser → SchemeManager.GetBusPointsDictionary
→ PointParser.ParseBusPoints (логические адреса РМ, проверка шин отложена)
→ CommandTranslationManager.BuildTranslation / AnalyzeSourceCore
→ CheckVshModel → ExplicitBusPointsValidator.Resolve
→ VshCommandModel.ModuleAssignments → физический BusPointsDictionary
→ PtCommandFormatter / OtCommandFormatter → SchemeFormatter.FormatChain
```

ПТ/ОТ принимают отдельные А1…А4/В1…В4 (латиница/кириллица), префикс до первого
двоеточия относится ко всему списку до следующей `*`; составные логические имена
сохраняются. Общий механизм `PointParser` раскрывает диапазоны со знаком и шагом,
например `*А2:Х1/1-5(2)*` или `*А2:Х1/5-1(-2)*`. Пустой блок `**`, неизвестная
точка/шина, пропущенная точка в списке или недоступная пара/точка — ошибки, а не
пустой/частичный план. Ключи П/С распознаются, но блокируются `KEY005`, поскольку
КИ не реализована. Выдержка обеих команд — 5–99990 мс (0,005–99,99 с);
ПТ и ОТ хранят секунды в Time, исходную запись — в TimeSource. Проверка
диапазона выполняется в парсерах, за пределами диапазона ОТ — OT002.
Без блока точек команда только со временем — пауза.

`ExplicitBusPointsValidator` индексирует группу по ведущему шасси/модулю, выбирает
физический МКР назначенной пары и проверяет `PointCount` и ошибки ВШ. `PointModel`
сохраняет `Mnemonic`, реальный `DeviceNumber.ModuleNumber.PointNumber`, `RmAddress`
(реальный исходный адрес РМ) и `LegacyRmAddress` (если отличается); РМ не подменяется.
Одна логическая точка может присутствовать на нескольких отдельных шинах. Например,
при РМ `1-6=1.2.1-6`, ВШ 4Ш с соседним МКР 1.3, `*А2:1,3,4*В1:1*`
отображается для А2 как `1. *1[1.3.1],3[1.3.3],4[1.3.4]`, для В1 как
`2. *1[1.2.1]`; нумерация с единицы в каждой команде.
GEN027 привязан к исходной группе шины (при неоднозначности — к команде); GEN006 —
неизвестная логическая точка. ПТ/ОТ, СК и ВИ с ошибками не показывают ложный план;
`FormatErrors` выводит конкретную диагностику, для явно пустого блока сохраняется
сообщение об отсутствии точек. Специализированные body builders сериализуют
список единожды, не дублируя его при формировании `SourceLines`.

СК `*А1,В2*` проверяет отдельно каждую шину по активной структуре ВШ; без списка —
общий сброс точек. Ошибочный список не превращается в общий сброс;
`CkCommandValidator` сохраняет запрет СК при 2Ш. ВИ с явной парой дополнительно
проверяется по активной стойке источника. ГИ, КН, КИ, ЦГ и историческая внутренняя
адресация БК в рамках этой доработки не реализованы. Детали и ограничения:
[#1251](investigations/vsh-explicit-buses-1251.md),
[#1252](investigations/vsh-explicit-buses-1252.md).

Оба редактора исходной программы подключают `InlineCommandSuggestionController`.
Фоновая диагностика прикладывает к предупреждению точное изменение исходника, если
результат можно получить без пользовательского решения. `WarningSourceSuggestionFactory`
формирует вставку, замену или удаление для `ЗР`, дублирующихся ключей, игнорируемых
напряжения и тока, значений по умолчанию СИ/ИЕ/времени, преобразования ПЭ в ПР и
дополненного диапазона точек. Отсутствующая ВШ обрабатывается отдельно: используется
рассчитанная `CheckVshModel` полная команда и место после блока РМ. При наведении
контроллер показывает исправление полупрозрачным текстом, не изменяя документ;
`Tab` применяет его одной операцией Undo, а `Esc` или закрытие диагностической карточки
скрывает подсказку. Если пользователь игнорирует предложение, штатная трансляция
сохраняет прежнее автоматическое поведение и предупреждение.

`ParseSourceCommand` восстанавливает физические номера строк после удаления
пустых строк и комментариев. Текст до первого корректного заголовка теперь
возвращается как ошибка, односимвольная неизвестная мнемоника не теряется,
последняя команда также проверяется на дублирование номера/мнемоники.
`MapDiagnostics` уточняет диапазон через `IssueSelectionHintResolver` в пределах
команды, маскирует комментарии с сохранением колонок, иначе отмечает строку команды.
Незакрытый комментарий получает предупреждение у открывающего разделителя:
оставшийся текст транслятор считает комментарием.

#### Error flow

Parser/validators add `ErrorItem`/`WarningItem` from
`Ask.Core/Services/Errors/Translation`. `CriticalTranslationErrorClassifier`
определяет блокирующие ошибки. UI отображает snapshot через `TranslatorItem` и
error-list controls.
Модели, созданные для ошибок разбора до определения номера команды, могут иметь
`BaseCommandModel.CommandNumber == null`. `TranslationServices.IsBreakpointAllowed`,
`BuildNumCommandWithMnemonic` и `BuildBreakpointState` исключают такие модели только из навигации и сохранения точек
останова; сама модель остаётся в `TranslatorItem.TranslationModels` и таблице диагностики.
Поэтому ошибочная программа открывается в трансляторе с ошибками и не прерывает создание
вкладки через `int.Parse`.

#### Files

- `MainWindow/Services/TranslationServices.cs`
- `Ask.Engine/ControlCommandAnalyser/CommandTranslationManager.cs`
- `Ask.Engine/ControlCommandAnalyser/Parser/CommandPostAnalyzer.cs`
- `Ask.Engine/ControlCommandAnalyser/Parser/`
- `Ask.Engine/ControlCommandAnalyser/Formatter/`
- `Ask.Engine/ControlCommandAnalyser/RmTranslation/`

Команда `ВИ` поддержана транслятором и исполнительным контуром:
`ViCommandParser` → `ViCommandModel` → `ViCommandFormatter`. Парсер принимает
отключение источника, установку U/I без шин и установку U/I с парой
`+A2,-B2`, `+A3,-B3` или `+A4,-B4`, доступной настроенным ПИНТ и УКШ и представленной
установленным в том же тестере модулем МКР с соответствующим `BusType`, а также условие `Б`
перед блоком `*...*`. Напряжение и ток
распознаются по единицам независимо от порядка. Источник разрешается по настроенному
`IPowerSupply.PintNumber` (1–4) среди всех записей `PowerSupplies`; отсутствие и
дублирование номера ПИНТ считаются ошибкой. Аппаратный `Number` найденного источника
сохраняется в модели для последующего разрешения устройства внутри тестера.
Диапазоны и шаги берутся из `IVoltageManager`/
`ICurrentManager`; доступные пары берутся из `IAttachableDevice.SupportedBusPairs`,
после парсинга `ExplicitBusPointsValidator.ValidateSupplyBuses` проверяет наличие
пары в активной стойке ВШ по `ChassisStands` источника.
`CommandExecutorRegistry` обнаруживает `ViCommandExecutor` по reflection. Исполнитель
разрешает `IPowerSupply` и `ISwitchingDevice` по сохранённому парсером номеру тестера,
при явной паре проверяет действующую `RelayBusSelection.ValidateSupplyPair` и
фактическое подключение линий до инициализации/выдачи напряжения, сохраняя
прежние аппаратные проверки пары по ПИНТ, УКШ и МКР шасси источника.
Только затем регистрирует оба устройства в `EquipmentService` и инициализирует их. Перекоммутация
выполняется при выключенном выходе источника: для включения задаются ток и напряжение,
затем ПИНТ подключается к паре шин либо отключается от ранее занятой пары, после чего
выход включается. Для варианта с шинами исполнитель читает операционный регистр источника
и требует стабилизацию напряжения; при стабилизации тока выход выключается, а ПИНТ
отключается. ВИ только с номером выключает выход, отключает ПИНТ и сбрасывает U/I к
настроенным минимальным значениям. Ошибка коммутации не позволяет включить выход.
Условие `Б` передаётся в `ConnectorManager` и отменяет штатную задержку 10 мс после
подключения/отключения ПИНТ; остальные вызовы capability сохраняют задержку по умолчанию.

`PointParser.SplitTokens` раскрывает перечисление контактов `х57/[2,11]` внутри
цепи. `AddressExpansionService` раскрывает диапазон имён разъёмов перед `/`.
`ControlAddressTranslationEngine` для согласованной записи `К1-К6/1=1.6.1-6`
связывает контакт 1 разъёмов К1…К6 с адресами `1.1.1`…`1.6.1`;
обычные диапазоны машинных контактов сохраняют прежнее раскрытие.

### Execution Engine

#### Purpose

Координирует lifetime запуска, последовательность команд, breakpoints, pause/step,
equipment preparation, протокол, stop/finalize и аварийный `КЦ`.

#### Entry Points

`RunControl.Start(models)` строит `ActionSettings { StartDelegate = StartTest }`
и вызывает `ProtocolUI.StartAsync()`.

#### Control-program execution flow

```text
RunControl.Start(models)
→ ProtocolUI.StartAsync()
  → Idle + проверка кроме `CheckType.SelfTest`: чтение флагов сбоя `ChassisManagers.GetAllAsync()`
    → сбой любого настроенного АСКМ: штатное сообщение «Не удалось выполнить включение питания системы»;
      кнопка запуска восстанавливается, выполнение не создаётся
  → рабочий режим + `ActionSettings.CheckPower`: проверка `SystemStateManager.IsActivePower`
    → питание отсутствует: сообщение об ошибке, кнопка запуска восстанавливается, выполнение не создаётся
    → Idle, специальный запуск с `CheckPower == false` или root-настройка
      `ExecutionConfig.DisablePowerCheck`: проверка физического питания пропускается
→ ActionExecutor.StartAsync(ActionSettings)
  → ExecutionRunGuard.TryAcquire
  → clear protocol/errors and reset StepControlManager
  → ExecutionSystemResetService.ResetAsync clears global execution state
  → ActionSettings.PreActionDelegate (if any)
  → Task.Run(ActionSettings.StartDelegate)
→ RunControl.StartTest(...)
  → new CommandExecutionManager(ProtocolUI, editor, models, opkPath)
  → subscribe AddError/ClearError
  → CommandExecutionManager.ExecuteAllAsync()
    → ValidateInputsAsync (все ошибки перевода и диапазоны ППУ до первой команды;
      подробности: раздел breakdown-voltage-ranges)
```

#### Command dispatch flow

```text
CommandExecutionManager.ExecuteAllCoreAsync loop
→ IUserInteractionService.WaitIfPausedAsync
→ editor.SetActiveLine
→ BreakpointHandler.OnBreakpointHitAsync
→ CommandMessages.ShowBreakpointHitAsync (публикация заголовка без ожидания паузы и проверки пошагового режима)
→ CommandExecutorRegistry.TryGet(mnemonic)
→ capture ProtocolModel snapshot протокола результатов
→ ControlProgramCommandExecutionContext.Enter
  → new CommandExecutionContext
  → ICommandExecutor.ExecuteAsync(context, ProtocolModel)
  → вложенные UserActionHelper и ProtocolPostOutputController не открывают
    Retry/Continue/Finish и не применяют StopOnError внутри команды
→ определить ошибки, добавленные всей попыткой команды
→ StopOnError OFF или ошибок нет: принять попытку
→ StopOnError ON и есть ошибки: IUserInteractionService.ConfirmControlProgramCommandRetryAsync
  (errorCount, commandNumber, mnemonic) → ProtocolUI → MessageBoxCustom, заголовок «ПОВТОРИТЬ?»;
  сообщение «В команде {commandNumber} {mnemonic} обнаружены ошибки.» без количества;
  этот вызов передаёт titleFontSize: 28.5 (обычный размер заголовка MessageBoxCustom — 19)
  и вопрос о повторе команды (`YesNoCancel`)
  → Да: сохранить все шаги попытки в левом экранном протоколе,
    восстановить ProtocolModel протокола результатов и отбросить ещё не
    опубликованные ErrorItem → повторить весь ICommandExecutor
  → Нет: принять последнюю попытку и перейти дальше
  → Отмена: закрыть диалог, оставить выполнение в ожидании и показать штатные
    кнопки Repeat/Continue/Finish для изучения левого протокола перед решением
→ CompleteCommandAsync(hasErrors) только для принятой попытки
→ для `КЦ` — `ICommandCompletionHandler.OnCommandCompletedAsync`; окно ввода реквизитов
  откладывается в `CommandExecutionManager.AfterEquipmentResetDelegate`
→ кнопка следующей команды видна только вместе с «Продолжить» на паузе
  (`Visibility` привязана к `ContinueButtonTop`): `RequestNextCommandAsync`
  задаёт `_pendingJumpCommand` следующей командой; `IExecutionCommandJumpGate.InterruptCurrentCommand`
  снимает паузу и пошаговый режим, сигнализирует прерывание в ближайшем execution checkpoint;
  `UserActionHelper` пропускает `CommandJumpRequestedException` без преобразования в аппаратную ошибку;
  обработчик перехода переиспользует `CommandJumpService.PrepareAsync`
  (сообщение о переходе и общий сброс оборудования)
  → только для кнопки следующей команды: `PauseBeforeNextCommandAsync` → `ProtocolUI.PauseAsync`;
    следующая команда выделена в редакторе, её исполнитель запускается после действия пользователя
→ apply JumpToCommandNumber for УП
```

`CommandExecutorRegistry` reflection-сканирует `Ask.Engine` и создаёт все concrete
`ICommandExecutor`. Текущие executors: `ОК`, `РМ`, `СП`, `СК`, `ВШ`, `ПТ`, `ОТ`,
`ЦУ`, `УП`, `КЦ`, `КС`, `ИЕ`, `ЭТ`, `ПР`, `СИ`, `ПИ`, `НЕ`, `ОС`.

#### Explicit bus execution

`RmCommandExecutor` до инициализации сверяет `RelayBusSelection.ValidateTranslatedPlan`
для следующих моделей ВШ (до следующей РМ) с актуальным `BusInventory`. Проверяются
граница рабочего места, состав всех использованных групп, назначения, `PointCount` и
поддержка пары. `EquipmentService.AnalyzePoints` получает исходные РМ-точки,
назначения всех членов этих групп и физические точки ПТ/ОТ; `ValidateRuntimeModules`
проверяет наличие и характеристики реальных экземпляров до инициализации.
Вспомогательные блоки используются для коммутации, но `PointsMap`/`AnalyzedPoints`
сохраняют исходную РМ; выбор УКШ и обычных измерителей остаётся по её шасси
(`GetMeasurementChassisNumbers`). Инициализация МКР и УКШ требует успеха, затем
`DeviceResetService.ResetDevicesAsync(requireSuccessfulReset: true)`; сбой подготовки
прерывает РМ и очищает список валидного оборудования, а зарегистрированные попытки
остаются доступны общей финализации.

```text
RmCommandExecutor → RelayBusSelection.ValidateTranslatedPlan → EquipmentService.AnalyzePoints
→ ValidateRuntimeModules → InitializeModulesAsync → DeviceResetService.ResetDevicesAsync
VshCommandExecutor → RelayBusSelection.ApplyAsync → проверка runtime-плана → BusManager
PtCommandExecutor / OtCommandExecutor
→ DeviceManager.RelayModule.BusManager.ValidatePointBusOperationsAsync
→ RelayBusSelection.ValidateCurrentStructure / EnsureAsync
→ RelayPointBatchCommutator → PointManager (Ask.Device.Runtime)
CkCommandExecutor → RelayBusSelection.SelectedLines / ValidateResetTargets
→ ValidateCurrentStructure → PointManager.DisconnectingAllPointFromBusA / DisconnectingAllPointFromBusB
```

`RelayBusSelection` принадлежит контексту запуска в `CommandExecutionManager`: до
первой коммутации ВШ проверяет снимок/состояние всех нужных экземпляров, сохраняет
выбранную структуру только после успешного подключения линий. При подключённых
точках запрещены несовместимые изменения. ПТ/ОТ выполняют уже разрешённые реальные
адреса и конкретную сторону A/B; `ValidatePointBusOperationsAsync` проверяет все
адреса/ёмкость/линию до коммутации каждой фазы. При подключении `EnsureAsync`
восстанавливает лишь выбранную ВШ структуру, если линии сброшены и точки не
подключены; при нормальном ходе команды не переключают ВШ повторно. `FormatExplicitPointPlan`
добавляет в протокол «План адресации ВШ» с логическими и физическими адресами.
`RelayPointBatchCommutator` группирует только непрерывные диапазоны по модулю/шине,
вызовы ПТ/ОТ с `requireSuccess: true` прерываются при неподтверждённой операции.

ПТ с выдержкой подключает точки, ждёт и отключает те же точки; ОТ отключает,
ждёт и подключает обратно. Без блока точек и при заданном времени выполняется
только пауза. Допустимый диапазон 5–99990 мс; ПТ и ОТ используют секунды
модели (см. [контракт времени](#command-time-contract)), задержка через
`TimeSpan.FromSeconds` и `DelayWithPauseAsync`, без вторичного преобразования
по TimeSource. При отмене обратная фаза не выполняется отменённым токеном:
штатная финализация пытается сбросить зарегистрированные устройства.
СК сбрасывает только точки на явно выбранных линиях либо на всех активных линиях
без списка, предварительно проверяя наличие всех целевых МКР; назначение пар ВШ
сохраняется. `PointManager` в `Ask.Device.Runtime/Function/ModuleRelayControl/PointManager.cs`
при отказе одиночного, верифицированного или группового отключения оставляет
последнее подтверждённое состояние в кэше, чтобы повтор СК не пропустил точки.
Ошибки конфигурации обнаруживаются до записи, но отказ аппаратуры во время
коммутации может оставить частичное состояние: успешный физический сброс не
гарантируется. Интеграция проверяется с фейками, а не на реальном оборудовании.

Связка операторского вопроса `ЦУ` и условного перехода `УП`:

`CuCommandParser.Parse` удаляет из текста сообщения только последний `?` как
признак вопроса: `40 ЦУ Тест?` → `MessageText = "Тест"`,
`40 ЦУ Тест??` → `MessageText = "Тест?"`. Остальные знаки сохраняются;
`SourceLines` содержит исходный текст. `CuCommandExecutor.ShowQuestionDialog`
передаёт `MessageText` в окно с заголовком `ПОДТВЕРДИТЬ?`. При ключе `Д`
исполнитель также добавляет `MessageText` в `ProtocolModel.Info`, поэтому итоговый
протокол содержит строку `DOC <номер> ЦУ: <текст>`.

```text
CuCommandExecutor.ExecuteAsync
→ CuCommandModel.CuType == Question
→ CommandExecutionManager.GetNextCommand
→ MessageBoxCustom.Show(YesNoCancel)
  → Yes: LastRejectFlag = false, выполнение продолжается
  → No + следующая модель UpCommandModel: LastRejectFlag = true без останова
    → UpCommandExecutor.ExecuteAsync
    → context.JumpToCommandNumber(TargetLabel)
    → CommandExecutionManager.ResolveJumpIndex
    → индекс основного execution loop заменяется индексом целевой команды
  → No без следующей UpCommandModel или Cancel/Esc:
    → IUserInteractionService.WaitUserActionAsync(deviceTask: true)
    → Continue/Retry/None: временный останов завершается без условного перехода
    → другое действие: OperationCanceledException и штатное аварийное завершение
```

#### Addressed reset of test equipment

Широковещательный UDP-сброс удалён. Для каждого запуска `ActionExecutor`
создаёт отдельный `ExecutionSession`, которому принадлежит
`EquipmentUsageSession`:

```text
ActionExecutor.StartAsync
→ ExecutionSession
→ EquipmentUsageTracker.BeginSession
→ StartDelegate / PreActionDelegate / StopDelegate inherit execution context
→ production IDevice built by DeviceBuilder
→ DeviceApplicationComposer
→ EquipmentTrackingConnectable
→ first Initialize/Connect/Disconnect/Reset attempt
→ EquipmentUsageTracker.Register(IDevice)
```

Учёт происходит до фактической операции, поэтому неудачная попытка подключения
тоже делает устройство использованным. Устройство, которое только присутствует
в конфигурации, но до которого выполнение не дошло, в mandatory reset не попадает.
Повторные обращения к тому же runtime-экземпляру не дублируют запись.

Все terminal paths сходятся в одном finalizer:

```text
SUCCESS / FAILURE / EARLY RETURN
USER FINISH / STOP / ABORT
CANCEL / OperationCanceledException
TIMEOUT / HARDWARE ERROR / COMMUNICATION ERROR / EXCEPTION
→ ActionExecutor.FinalizeAsync (isExit prevents duplicate finalizer entry)
→ ExecutionFinalizer.RunMandatoryStepsAsync
  → EquipmentExecutionContext.EnterMandatoryFinalization
  → cancel and await ProcessTask
  → run scenario StopDelegate
  → read the captured EquipmentUsageSession
  → snapshot used equipment
  → DeviceResetService.ResetDevicesAsync(
      usedDevices,
      ProtocolUI,
      CancellationToken.None)
  → clear executor/session state
  → reset global execution state
  → addressed reset is awaited before inspection-protocol construction, control-program completion output and persistence
```

Запуск кнопкой и горячей клавишей не меняет панель до принятия запуска
`ActionExecutor`: сначала проверяются `_isStartPending`/`IsActive`, питание и
глобальный `ExecutionRunGuard`. `_isStartPending` закрывает повторный вход в
`ProtocolUI.StartAsync`, включая асинхронную подготовку; отклонённый запуск
сохраняет предыдущий протокол и состояние кнопок. Сообщения об отказе из-за
питания или занятого глобального слота обходят паузу и пошаговое ожидание.
После захвата слота `ActionExecutor.StartAsync` показывает кнопки выполнения
и очищает протокол. `ExecutionFinalizer` не показывает кнопку запуска:
она возвращается из `ActionExecutor.FinalizeAsync.finally` после всех операций
вывода/сохранения. Снятие `IsActive`, освобождение глобального слота,
завершение `_finalizationFinished` и восстановление кнопки выполняются в одном
вызове UI Dispatcher. Нажатие во время финализации не меняет панель и не
запускает второй сеанс. Regression-проверка реального `ProtocolUI`:
`Ask.UI.UnitTests/Features/ProtocolNew/Execution/ExecutionRestartTests.cs`.

`ActionExecutor` захватывает ссылку на `EquipmentUsageSession` перед запуском
финализатора. Остановка фоновой задачи очищает только ссылку на `ProcessTask`;
сам execution session освобождается после обязательного сброса. Поэтому очистка
задачи не может удалить список оборудования до формирования snapshot.

Главный invariant:

```text
Every execution terminal path
→ Mandatory finalization
→ Reset every equipment item used by that execution
→ Finish
```

Финальный reset выполняется независимо от промежуточных reset внутри алгоритма.
Локальные `FinalizeAsync`/`FinalizeMeasurement` сохраняют только сценарные
результаты и внутреннее состояние; аппаратная гарантия принадлежит
`ExecutionFinalizer`.

Обязательный сброс:

```text
EquipmentUsageSession.GetUsedDevices
→ DeviceResetService.ResetDevicesAsync
→ последовательно для каждого уникального устройства
  → для `IRelaySwitchModule` сначала `PointManager.DisconnectingAllPoint`
  → затем `DisconnectActiveBusesAsync`
    → `BusManager.GetConnectedBuses`
    → `BusManager.DisconnectBusAsync` для каждой активной шины
  → для остальных устройств `IConnectable.ResetAsync`
  → Transport → адресный UDP/TCP/COM/USB driver
  → bool/exception проверяется отдельно для устройства
  → результат записывается в лог и протокол
→ false/exception/output error
  → log
  → next device
```

В mandatory finalization интерактивное меню
`Repeat/Continue/Finish` не открывается. Уже отменённый execution token не
передаётся сбросу. В Idle используется тот же публичный `IConnectable.ResetAsync`;
симулированная ошибка одного устройства фиксируется и не прерывает попытки
сброса остальных.

Вне mandatory finalization `DeviceResetService` сохраняет обычное интерактивное
поведение `Repeat/Continue` для промежуточных алгоритмических сбросов (`ОС`,
command jump и self-check stages). Исключение — подготовка РМ: `EquipmentService`
передаёт `requireSuccessfulReset: true` и токен запуска, поэтому неподтверждённый
сброс не позволяет продолжить подготовку без успешного повтора; mandatory
finalization по-прежнему пытается сбросить все зарегистрированные устройства.

В программе контроля команда `КЦ` оформляет завершающий блок, но не сбрасывает
оборудование. Единственный Reset выполняет общий mandatory finalizer. Порядок
финальных шагов в `ExecutionFinalizer.FinalizeAsync`:

```text
cancel/await process and StopDelegate
→ reset executor/session state
→ ExecutionSystemResetService.ResetAsync
→ reset used equipment (await DeviceResetService.ResetDevicesAsync)
→ deferred KЦ protocol metadata dialog (if protocol generation and dialog are enabled)
→ print current streaming protocol when enabled
→ DisplayCompletionAsync (build inspection protocol except ControlProgram/Metrology)
→ completion notification
→ AppendControlProgramCompletionAsync for ControlProgram
→ save streaming and inspection protocols
```

Сообщения о результате сброса могут быть добавлены в потоковый протокол
непосредственно во время `DeviceResetService`; поэтому утверждение, что любое
заполнение протокола начинается только после сброса, неверно. После возврата
операции сброса выполняются построение итогового inspection protocol,
ввод реквизитов протокола, финальный блок `КЦ` и сохранение. Ввод реквизитов
запускается только после завершения команды `КЦ` и возврата финального сброса
оборудования. Сброс устройств внутренне обрабатывает
исключения и `false` по каждому устройству, пишет ошибку и переходит к следующему;
в mandatory finalization интерактивный Retry/Continue не запускается. Если
`resetUsedEquipmentAsync` всё же выбрасывает исключение, `RunMandatoryStepsAsync`
логирует его и продолжает следующие независимые mandatory steps. Таким образом,
ошибка сброса не блокирует формирование итоговых данных в текущей реализации.

Для `CheckType.ControlProgram` отдельный заголовок
`Завершение теста` не выводится, поэтому результаты финального сброса остаются
в блоке `КЦ`.

При exception:

```text
executor throws
→ CompleteCommandAsync(true)
→ ExecuteKscOnExceptionAsync
→ show execution error
→ find last KscCommandModel
→ KscCommandExecutor.ExecuteAsync
→ rethrow original exception
→ ActionExecutor catches/finalizes
```

Аварийный `КЦ` выполняется в `EquipmentExecutionContext` как обязательное
завершение: ошибки оборудования в этой области протоколируются без нового
интерактивного цикла.

#### Strategies

- `ConnectedPointChecker` — проверяет соединённые цепи и формирует единый
  `AlgorithmExecutionResult`; непосредственная публикация результата выполняется переданным
  измерительным делегатом конкретного command executor через
  `IMeasurementResultMessageExecutor`, поэтому checker не дублирует строки `НОРМА`/`БРАК`;
- `DisconnectionCheckExecutor` выбирает `MethodExecutor`,
  `NodeAccumulationChecker`, `NodeFullChecker` или pairwise strategy;
- `MethodExecutor`, `NodeAccumulationChecker`, `NodeFullChecker` и `PairwiseFirstPointChecker`
  возвращают единый `AlgorithmExecutionResult`; формирование и публикация их заголовков,
  этапов локализации, диагностических сообщений и готовых результатов измерения проходят
  через `CommandMessages`, `ExecutionMessages` и `MeasurementMessages`. Общий делегат
  разобщающих стратегий дополнительно передаёт строку фактически скоммутированных точек;
  `PiCommandExecutor` использует её для качественного результата ACW/DCW, а исполнители
  ПР/СИ принимают параметр без изменения числовой семантики своих измерений;
- `NodeFullChecker` после выполнения алгоритма полного узла снимает цепи с шины `B`,
  чтобы вложенные `ПИ/СИ*` и самостоятельные `СИ` не оставляли МКР физически подключённым;
- `PairwiseFirstPointCheckerAlt` — специальная ЭТ-проверка; обходит все группы, цепи и точки,
  сохраняя брак каждой текущей точки независимо (ошибка текущей точки не блокирует следующую
  точку той же цепи); порог `100 Ом` применяется только к предварительному контролю физического
  подключения отдельных точек, а перегрузка при измерении пары определяется через
  `MeasurementValueFormatter.IsOverloadValue` по фактическому признаку `Overload`; такая
  перегрузка не регистрируется как отдельная ошибка каждой пары, а откладывается до локализации,
  которая формирует одну агрегированную ошибку по найденным фрагментам цепи;
  `EhtHighResistanceLocalizationService` запускается после принятого результата выше верхней
  границы либо после `Overload` предварительного измерения пары, повторно измеряет такие точки и
  рекурсивно разбивает цепь на связные фрагменты аналогично локализации ПР; если повтор не
  подтверждает точное разбиение, исходный верхний брак
  сохраняется для всей проверяемой цепи; результаты ниже нижней границы остаются обычными ошибками
  пары и не участвуют в разбиении; возвращает
  `AlgorithmExecutionResult`, а создание и публикацию измерений, ошибок подключения точек и
  debug-сообщений делегирует `Ask.Protocol.Messages`;
- измерительные делегаты проверки разобщения ПР используют
  `MeasurementResultEvaluator.EvaluateDisconnection`: разрыв подтверждается только при
  `value > DisconnectedLowerLimitResistance`; состояние `Overload` также подтверждает разрыв,
  а равенство порогу считается браком. Обычная проверка соединения ПР продолжает использовать
  диапазонный `MeasurementResultEvaluator.Evaluate`;
- `FaultChainMeasurementService` — повторно измеряет проблемные цепи и возвращает
  `AlgorithmExecutionResult`; модель ошибки формирует `MeasurementMessages`;
- `EhtCommandExecutor`, `IeCommandExecutor`, `KsCommandExecutor`, `NeCommandExecutor`,
  `PiCommandExecutor`, `PrCommandExecutor` и `SiCommandExecutor` реализуют
  `IMeasurementResultMessageExecutor`, причём каждый executor явно объявляет собственный
  `PublishMeasurementResultAsync`; в `CommandExecutorBase` реализации этого контракта нет.
  Метод принимает `MeasurementResultMessageContext`, применяет правила проверки конкретной
  команды, сохраняет фактически опубликованное значение после Idle-симуляции, публикует
  итоговый/промежуточный результат через `MeasurementMessages` и возвращает `bool` алгоритму.
  Для `PiCommandExecutor` аппаратный `Fail` немедленно формирует неуспешный результат;
  при `Pass` итог дополнительно проверяется по допустимому диапазону тока. ПИ публикуется через
  `MeasurementMessages.PublishInsulationStrengthResultAsync`: измеренное значение тока не
  выводится, пользователь видит качественный результат `НОРМА` или `ПРОБОЙ`. `SuccessOverride`
  также используется для принудительных результатов служебных измерений `ЭТ`, а
  `IsOverloadExpected` сохраняет обратный проход `НЕ`;
- эти же executors передают единый
  `AlgorithmExecutionResult` в `ProtocolModelExtensions.AddResult`; расширение находится
  в `Ask.Protocol.Messages/Extensions/ProtocolModelExtensions.cs` и внутри раскладывает
  ошибки и информационные сообщения по коллекциям `ProtocolModel`;
- `ParallelTestRunner` публикует этап отключения точек через `ExecutionMessages`, затем для
  каждого `IRelaySwitchModule` вызывает `PointManager.DisconnectingAllPoint`; прямой
  `ConnectableManager.ResetAsync` для МКР здесь не используется, поэтому команда
  `2.1.0.0.` не отправляется. Результат фактической групповой команды публикуется один раз
  как сообщение диапазона точек, а
  `CiGroupMethodExecutor` передаёт ошибки подключения и результаты измерения в
  `ExecutionMessages`/`MeasurementMessages` и использует логический признак успеха;
- `MeasurementMessages` формирует тексты брака узлового и группового методов через
  `MeasurementFailureMessageBuilder`; `MeasurementLimitKind`, старые
  `GroupMethodProtocolBuilder` и `NodeMethodProtocolBuilder` удалены из `Ask.Engine`;
- `MeasurementMessages.PublishInsulationStrengthResultAsync` и
  `MeasurementMessageBuilder.BuildInsulationStrengthResult` централизуют пользовательский
  результат прочности изоляции для обычных и программных проверок: заголовок содержит
  проверяемые точки и допустимый диапазон тока, успешный результат получает статус `НОРМА`,
  неуспешный — текст `ПРОБОЙ` и статус `БРАК`. Измеренный ток остаётся во внутреннем
  `BreakdownMeasurementResponse` и алгоритме сравнения, но не выводится как результат.
  Entry point используется узловыми, групповыми и control-program исполнителями PI ACW/DCW;
- все методы публикации `MeasurementMessages` требуют явный `CheckType`: метрологические
  исполнители передают `CheckType.Metrology`, исполнители программ контроля —
  `CheckType.ControlProgram`, обычные тесты — `CheckType.Test`, самоконтроль оборудования —
  `CheckType.SelfTest`. `MeasurementMessagePublisher` централизованно игнорирует настройки
  видимости итоговых и промежуточных успешных результатов для метрологии; для остальных
  типов сохраняет фильтрацию через `DeviceDisplayConfig`. Ошибочные результаты настройками
  видимости не скрываются;
- `BaseMeasurement.MeasurementPointsDisplay` централизованно форматирует обе введённые
  точки из `BaseMeasurement.Points`. Метрологические PI ACW/DCW при штатном измерении
  продолжают публиковать результат по фактически выдаваемому напряжению через KN-проверку;
  при `BreakdownMeasurementStatus.Fail` они отдельно публикуют PI-результат `ПРОБОЙ` и
  прекращают шаг. Остальные метрологические режимы также используют
  `MeasurementMessages.PublishResultAsync`. Отдельные сообщения допустимого диапазона
  (`RangeMessages.PublishAllowedRangeAsync`) метрологические режимы не публикуют;
- исполнители команд передают исходные строки в `CommandMessages.FormatSourceLines`;
  `CommandExecutionContext.ProtocolSourceLines` по умолчанию ссылается на `Command.SourceLines`,
  но позволяет вложенному executor вывести полный текст родительской команды;
  `CommandExecutorBase` больше не содержит форматирование текста протокола;
- `DeviceManager` — grouped facade для relay/switch equipment operations.

`ПИ` вызывает `СИ` как вложенный executor до и после основной ACW/DCW-проверки.
В начале выполнения `PiCommandExecutor` без отдельного ключа добавляет в
`ProtocolModel.Info` краткую строку с заданными напряжением и временем:
`DOC <номер> ПИ: Проверка прочности изоляции: <напряжение>, <время>`.
Оба контекста `СИ1`/`СИ2` получают в `ProtocolSourceLines` исходные строки `ПИ`, поэтому
левый протокол сохраняет параметры ПИ и адреса точек из программы контроля; самостоятельная
`СИ` продолжает использовать собственные `SourceLines`. Для вложенных этапов
`CommandMessages.FormatSourceLinesWithHeader` заменяет исходные номер и мнемонику заголовком
`ПИ/СИ1`, `ПИ/ПИ1` или `ПИ/СИ2`, не дублируя `номер ПИ` перед параметрами.
`РМ` вызывает `EquipmentService.AnalyzePoints` и готовит equipment state.

#### Pause, stop and command jump

`ActionExecutor` владеет `ExecutionSession`/`CancellationTokenSource`,
`ExecutionPauseController`, `ExecutionRunGuard`, `ExecutionFinalizer`.
`ProtocolUI` реализует `IExecutionController`, `IExecutionPauseGate` и
`IUserInteractionService`. Pause checkpoints проходят через
`WaitAtExecutionCheckpointAsync`. `ProtocolHotkeyController` не перехватывает
обычный ввод в `TextBox`/`ComboBox`, но разрешает доступные действия `R`
(повтор), `P` (продолжение/пауза) и `Esc` (завершение), даже если после команды
фокус остался в поле ввода. Command jump от F4 идёт:

```text
ProtocolUI.RequestCommandJump
→ CommandExecutionManager.RequestPausedCommandJumpAsync
→ CommandJumpService.SelectAsync
→ drawer events
→ ActionExecutor.InterruptPauseForCommandJump
→ CommandJumpRequestedException
→ CommandJumpService.PrepareAsync
→ CommandMessages.ShowCommandJumpAsync
→ DeviceResetService.ResetDevicesAsync
→ CommandExecutionManager resumes at selected command
```

Запуск из главного окна использует существующую инфраструктуру `MenuHotkeyBinder`:
`Ctrl+F5` привязан к видимой команде Run, а `Ctrl+F10` и `Ctrl+F11` — к скрытым
командам `RunStepByStepMode` (Step Over) и `RunStepIntoMode` (Step Into).
Обе пошаговые команды передают режим через `TranslationViewModel`
→ `TranslationServices.RunAsync`
→ `PrepareRun`
→ `RunControl.Start`
→ `ProtocolUI.StartAsync`
→ `ActionExecutor.StartAsync`, где режим включается после успешной предварительной
проверки перед запуском обработки.
Одиночные F10/F11 поглощаются при недоступном `Continue` без изменения состояния
исполнения (в частности, чтобы F10 не активировал меню WPF); при доступном `Continue`
они передают Step Over/Step Into существующим обработчикам кнопок. `ProtocolButtonController`
показывает оба шага в состоянии Paused,
в том числе при запуске через обычный режим; в Running они отображаются только
при активном пошаговом режиме. После пошагового ожидания `ProtocolPostOutputController`
показывает шаги в Running только если режим всё ещё активен; оставшегося
`StepControlManager.IsStepInto` недостаточно после выхода из режима. Обычный КС и аварийный КС переводят уже активный
step-over режим в обход завершающей команды, но не включают его при обычном запуске.
Одиночный F5 продолжает/ставит на
паузу согласно UI state; F5 во время пошагового ожидания отключает режим и
пробуждает ожидающую операцию. `DatabaseInitializationService.EnsureDefaultDataAsync`
создаёт недостающие строки горячих клавиш. `MenuHotkeyBinder` направляет три
фиксированных сочетания к соответствующим командам главного окна; универсальный
обработчик пропускает комбинации, уже занятые меню.

Настройка пошагового режима удалена. `SettingsExecutionDto.StepByStepMode`
и столбец SQLite сохранены для совместимости со старыми файлами БД, но
`ExecutionConfig.SetExecutionModel` игнорирует legacy-значение, а snapshot и
сохранение выставляют `false`. Единственный runtime state — `StepControlManager`;
он меняется обработчиками запуска/продолжения, breakpoint и пошаговых клавиш,
а загруженный `ProtocolUI` получает изменения через `ExecutionEvents.StepByStepModeChanged`
и синхронизирует локальное состояние `ActionExecutor`. Подписка принадлежит UI
и снимается при выгрузке контрола, а не накапливается на каждом экземпляре исполнителя.

`CommandExecutionManager` передаёт сообщения о неизвестной команде, запуске аварийного
`КЦ` и ошибке аварийного `КЦ` в `ExecutionMessages`; моделей экранного протокола сам не создаёт.

`ExecutionFinalizer` последовательно отменяет текущую задачу, очищает состояние
сеанса и глобальное состояние выполнения, затем ожидает адресный сброс оборудования.
После него печатает потоковый протокол при включённой настройке, показывает результат
и добавляет обязательный финальный блок программы контроля через
`ProtocolCompletionService.AppendControlProgramCompletionAsync` →
`ControlProgramCompletionMessageBuilder.Build` и сохраняет протоколы. Финальный блок
не зависит от настроек протокола и добавляется после остальных сообщений. Перед его выводом
`ProtocolUI.FinalizeCurrentCommandGroupAsync` → `ProtocolListBoxUI.FinalizeCurrentCommandGroupAsync`
закрывает последнюю группу команды, поэтому финальная зелёная запись отображается отдельно и не сворачивается
вместе с `КЦ` или другой последней командой. Все шаги выполняются внутри
`EquipmentExecutionContext.EnterMandatoryFinalization`; ошибка отдельного шага
логируется и не прерывает оставшиеся обязательные действия. Следовательно, сбой
сброса не предотвращает построение/сохранение итоговых данных в текущем порядке.
Кнопка запуска
возвращается после сохранения протоколов и освобождения исполнителя в
`ActionExecutor.FinalizeAsync.finally`.

#### Related configuration

`ExecutionConfig`: idle, step-by-step, delays, reactions and compatibility mode.
`ProtocolConfig`: command headers, step messages, printing and protocol templates.

#### Files

- `Ask.UI/Features/ProtocolNew/Execution/ActionExecutor.cs`
- `Ask.UI/Features/ProtocolNew/Execution/ExecutionFinalizer.cs`
- `Ask.UI/Features/ProtocolNew/Protocol/ProtocolCompletionService.cs`
- `Ask.UI/Features/ProtocolNew/Protocol/ControlProgramCompletionMessageBuilder.cs`
- `UI/Controls/Runner/RunControl.xaml.cs`
- `Ask.Engine/ControlCommandExecutor/Execution/`
- `Ask.Engine/ControlCommandExecutor/Executors/`
- `Ask.Engine/ControlCommandExecutor/BaseStrategies/`

### Equipment resolution and device persistence

#### Purpose

Разрешает configured devices из SQLite, сохраняет identity через cache, создаёт
runtime-классы и навешивает application adapters.

#### Equipment resolution flow

Во время `РМ`:

```text
RmCommandExecutor
→ EquipmentService.AnalyzePoints(points, map, UI)
→ ChassisManagers.GetByNumberAsync
→ SwitchingDevices.GetDevicesByNumberChassisAsync
→ RelaySwitchModules.GetDevicesByNumberChassisAsync
→ ValidationMessages.PublishEquipmentConfigurationErrorAsync при ошибке конфигурации
→ validate module point bounds
→ module.ConnectableManager.InitializeAsync + ResetAsync
→ switchingDevice.ConnectableManager.InitializeAsync + ResetAsync
→ cache AnalyzedPoints/ValidRelayModules/ValidSwitchingDevice
```

Измерительные executors позже используют `GetModuleByPoint`,
`GetBreakdownTesterOrThrow`, `GetFastMeterOrThrow` и `GetSwitchingDevice`.

#### Device materialization flow

```text
Static facade (RelaySwitchModules/FastMeters/etc.)
→ DeviceRuntime.Get*Async<TInterface>()
→ shared DeviceEngine
→ matching Provider CrudService<TDto>
→ AppDbContext / SQLite
→ DeviceEngine.Build<TInterface>(dto)
→ DeviceBuilder.Build
→ DeviceFactory.ResolveDeviceType(dto.DeviceClass)
→ Activator.CreateInstance
→ DeviceMapperRegistry.Apply
→ DeviceApplicationComposer.Compose
→ cache by (requested interface, DTO Id)
```

`DeviceFactory` ищет тип сначала через `Type.GetType`, затем в loaded assemblies,
потом грузит known assembly `Ask.Device.Runtime`. `DeviceClass` — persisted CLR
type name и compatibility-sensitive contract.

#### Files

- `Ask.Engine/ControlCommandExecutor/Execution/EquipmentService.cs`
- `Ask.DataBase.Engine/Static/DeviceRuntime.cs`
- `Ask.DataBase.Engine/Services/DeviceEngine.cs`
- `Ask.DataBase.Engine/Builder/DeviceBuilder.cs`
- `Ask.DataBase.Engine/Factory/DeviceFactory.cs`
- `Ask.Device.Application/Composition/DeviceApplicationComposer.cs`

### Metrology and hardware tests

#### Purpose

Production algorithms for metrology, node/group methods, relay switching tests and
self-control. Несмотря на папку `Ask.Engine/Tests`, это runtime production-код.

#### Entry Points

`MetrologyViewModel → MetrologyService.OpenMetrologyMode → MetrologyControlFactory`.
`TestViewModel → TestService`; `SelfTestViewModel → SelfTestServices`.

#### Metrology flow

```text
menu command
→ MetrologyService.OpenMetrologyMode(type)
→ MetrologyControlFactory.Create(type)
→ DI-created attributed UserControl
→ control prepares ActionSettings / ProtocolUI
→ mode algorithm in Ask.Engine.Tests.Metrology
→ BaseMeasurement template
  → CollectDevices
  → ConnectToEquipment
  → SetupCommutation
  → ConfigureMeter
  → PerformMeasurement override
    → MeasurementToleranceCalculator.TryCalculateAsync
      → MeasurementErrorDefaults.CalculateToleranceRange
      → при SystemExceptionBase: MetrologyMessages.PublishToleranceCalculationErrorAsync
        → MetrologyMessageBuilder → MetrologyMessagePublisher → IMessageOutputService
      → вызывающий режим прекращает текущий запуск при отсутствии диапазона
  → FinalizeMeasurement/result protocol
```

Метрология, программы контроля, системный и модульный самоконтроль используют стандартное
`ActionSettings.CheckPower == true`; в исполнителях самоконтроля отдельной проверки или обхода нет.

Для сопротивления в метрологических режимах ПР и КС ветка `PerformMeasurement`
имеет общий обязательный этап компенсации:

```text
ModePr.PrMeasurement.PerformMeasurement / ModeKC.KcMeasurement.PerformMeasurement
→ IMultimeter.ContinuityManager.CheckContinuityAsync /
  IMultimeter.ResistanceManager.MeasureResistanceAsync
→ ResistanceCompensation.SubtractSwitchResistance(Rизм, Rкомм,
  subtract: !ExecutionConfig.GetIsIdleModeEnabled())
  → Math.Max(0, Rизм - Rкомм) в Real или Math.Max(0, Rизм) в Idle
→ расчёт метрологической погрешности от ограниченного результата
→ проверка результата по LowerBound/UpperBound
→ MeasurementMessages.PublishResultAsync / PublishMetrologyMeasurementErrorAsync
→ UI и протокол
```

Та же функция компенсации вызывается только из production-алгоритмов команд ПР/КС
(`PrCommandExecutor`, `KsCommandExecutor`) и их метрологических режимов. Ограничение
выполняется до `MeasurementResultEvaluator`/ручной проверки диапазона и публикации.

Для команды СИ обе измерительные ветки `SiCommandExecutor`
(`NodeFullPerformMeasurementAsync` и `NodeAccumulationPerformMeasurementAsync`)
передают в `MeasurementResultEvaluator` диапазон `[rangeFrom, -1]`. Значение `-1`
означает отсутствие верхней границы: проверяется только `value >= rangeFrom`.
При заданной верхней границе evaluator проверяет обе границы включительно.

Attributed modes: КС, ИЕ, СИ, ПР, ПИ(DCW/ACW), КН(DCW/ACW), ЭТ.
Other runtime branches:

- `Ask.Engine/Tests/MethodExecutor/` — group CI/PI;
- `Ask.Engine/Tests/NodeMethod/` — node CI/PI;
- `Ask.Engine/Tests/RelaySwitchingModule/` — cross-connection/contact resistance;
- `Ask.Engine/Tests/SelfControl/` — module/system self-control.

#### Files

- `Ask.Core/Services/Metrology/MetrologyControlFactory.cs`
- `Ask.UI/Controls/ExecutorControls/MetrologyControls/`
- `Ask.UI/Controls/ExecutorControls/TestsControls/`
- `Ask.Engine/Tests/Metrology/`
- `Ask.Engine/ControlCommandExecutor/BaseStrategies/Data/ResistanceCompensation.cs`
- `Ask.Engine/Tests/RelaySwitchingModule/`
- `Ask.Engine/Tests/SelfControl/`

### Protocols and file formats

#### Источник программы в заголовке протокола

`ProtocolModel.GetProtocolText/GetProtocolWithErrorsText → GetProgramDescription` заменяет
`$ПРОГРАММА` на `ProgramName (источник)`: для диска источник — `Path.GetFullPath(ProgramPath)`,
для архива — `SourceArchiveName` (имя с расширением, без пути). Если источник отсутствует,
выводится только имя. `ProgramPath` сохраняет настоящий путь исполнения для остальных потребителей.

Путь архивного источника: `Ask.UI/Features/Archive/Views/ArchiveControl.xaml.cs`
`RunSelectedFileInExecutorAsync` фиксирует выбранный архив, извлекает файл во временный каталог
и публикует `RaiseOpenFileInEditorAgain(tempFilePath, Path.GetFileName(sourceArchivePath))`
→ `FileInteractionEvents.OpenFileInEditorAgain.SourceArchiveName`
→ `MainWindow/Services/RunServices.cs` → `FileService.OpenFileAsync/OpenFileWithLegacyConversion`
→ `IEditorDocumentService.OpenFile` → `UI/Services/FileManager/FileService.cs`
→ `FileOpenService.OpenFile/OpenNewFile` → `TextEditorModel.SourceArchiveName`
→ `MainWindow/Services/TranslationServices.cs` (копирование в перевод и `PrepareRun`)
→ `RunControl.SourceArchiveName` → `CommandExecutionManager` constructor
→ `ProtocolModel.SourceArchiveName`. Обычные открытия оставляют metadata пустой.
`KscCommandExecutor.GetProtocol` задаёт `ProgramName/ProgramPath`, а форматтер выбирает
архивное имя вместо временного пути. Проверка обоих шаблонов:
`Ask.UI.UnitTests/Services/Config/ProtocolProgramSourceTests.cs`.

Файловое логирование выполняется через `Ask.LogLib/LoggerUtility.cs` и NLog. `ConfigureInputLog`
добавляет target `inputLogFile` в текущую конфигурацию NLog при startup; `LogInput` использует
логгеры с суффиксом `_Input`, правило которых пишет в `logs/yyyy-MM-dd/input.log`, а общее правило
`*` одновременно направляет те же записи в `all.log`. Журналируются назначенные клавиши выполнения,
решение маршрутизатора, команды меню Ctrl+F5/F10/F11, действия кнопок протокола и смена состояния
панели управления. Произвольный текстовый ввод и все нажатия клавиш подряд не журналируются.

Диагностический журнал ASKTRACE: `Ask.Core/Services/Protocols/ExecutionLogCapture.cs`
подписывается на `LoggerUtility.LogMessageWritten` и `ExceptionLogged` на время запуска.
`ActionExecutor.StartAsync → ProtocolUI.StartLogCapture` начинает сбор после очистки протокола;
`ExecutionFinalizer` прекращает сбор после сохранения, включая логи финального сброса.
`ProtocolUI.IProtocolEntrySink.AppendLineAsync` регистрирует ссылки на сообщения; общий lock
упорядочивает их относительно логов. При сохранении позиции привязываются к итоговому snapshot,
в том числе после удаления сообщений повтора. Журнал включает общие логи приложения за интервал
запуска (не только оборудование); фоновые операции приложения тоже могут попасть в него.
`ProtocolStorageService → ExecutionProtocolHistoryService.SaveAsync →
ExecutionProtocolDiagnosticFormatter.FormatProtocolForStorage` сохраняет необязательный массив
`Logs` в существующем Brotli payload V3. Читаемая часть файла не содержит логов; старые файлы
без `Logs` продолжают открываться. `ExceptionLogged` дополнительно сохраняет `Exception.ToString()`.
`SavedExecutionProtocolUI(string)` восстанавливает ленту по `DebugAccessConfig.IsDebugEnabled`
и подписывается на `SystemStateEvents.DebugRightsChanged` только пока control загружен.
ROOT видит диагностические строки и блоки логов, остальные роли их не получают.
Строковый конструктор перезагружает представление при смене роли, однако текущие пути
`FileOpenService` и парный просмотр `FileService` восстанавливают сообщения в фоне и передают
готовую коллекцию в `SavedExecutionProtocolUI(IEnumerable<ShowMessageModel>)` без подписки
на смену роли: для применения новых прав требуется повторное открытие файла.
Логи не участвуют в итоговом вердикте,
печати и ASKRESULT/ASKREPORT. Сбор находится в памяти до сохранения; это не crash-журнал на диске.

#### Purpose

Обычные строки выполнения передаются в упорядоченную очередь `ProtocolListBoxUI.OutputQueue`.
Ввод имеет приоритет над обработкой порций. Критические записи, смена/завершение блока,
удаление и очистка выполняются в том же порядке и доступны для ожидания. Снимок включает
принятые строки до ближайшей ожидающей операции; промежуточный прогресс может заменяться.
Очередь ограничивает опережение исполнителя, если экран длительно не успевает за потоком.
На хвосте без фокуса или выделения крупные группы новых строк публикуются одним уведомлением WPF.
Автопрокрутка ограничена по частоте; маркеры пересоздаются только при изменении диагностики.
Служебный редактор создаётся при раскрытии и дописывает новые записи в документ.
`ShowMessageModel` читает снимок палитры; `ThemeManager` обновляет его после смены темы,
поэтому создание фоновых сообщений не обращается к Dispatcher для каждого цвета.

В живом `ProtocolUI` основным видом стал `DrawingProtocolViewport` без переключателя.
Он использует общие `DisplayItems`, группы, экспорт и навигацию по ошибкам, но рисует
видимые строки через `DrawingVisual`. Обычный ListBox отключён от коллекции и
возвращается только при ошибке отрисовки; просмотр сохранённых протоколов не изменён.
История общая и остаётся в памяти, это не дисковое хранилище.
Колесо и ползунок используют логические видимые строки; двойной клик даёт выделение фрагмента
в одном редакторе. F8 использует общий индекс ошибок, а большой блок сворачивается одной операцией.

`ProtocolUI` одновременно служит execution control, interaction/output service,
error list and host for execution + inspection protocols.

Финализация дожидается записи .askrun перед освобождением запуска, но
`ProtocolStorageService` сохраняет снимок в фоне. Диагностический JSON пишется
потоком в Brotli с уровнем Optimal; формат и полнота протокола не меняются.
В `ProtocolUI` над прокручиваемым протоколом видны этапы завершения, сбора
данных и записи. При сбое записи предупреждение остаётся до нового запуска.

#### Protocol flow

```text
executors/tests
→ IUserInteractionService.ShowMessageAsync
→ ProtocolUI
→ ProtocolEntryOutputService
→ execution protocol text + ShowMessageModel snapshot

ActionExecutor finalization
→ ExecutionFinalizer
├─→ ProtocolCompletionService.DisplayCompletionAsync
│  → InspectionProtocolBuilder
│  → ProtocolUI.ShowInspectionProtocol
├─→ ProtocolCompletionService.AppendControlProgramCompletionAsync
│  → ProtocolUI.FinalizeCurrentCommandGroupAsync
│  → ProtocolListBoxUI.FinalizeCurrentCommandGroupAsync
│  → ControlProgramCompletionMessageBuilder.Build
│  → ProtocolUI.ShowMessageAsync (отдельная зелёная последняя запись потокового протокола)
└─→ ProtocolCompletionService.SaveAndExposeAsync
→ ProtocolStorageService
→ ExecutionProtocolHistoryService
→ ExecutionProtocolDiagnosticFormatter.FormatForStorage
  (видимая строка + скрытая структурированная диагностика каждой записи)
```

`ProtocolEntryOutputService.ApplyStatusAndHighlighting → ShowMessageModel.GetQualityPrefix`
добавляет качественный префикс по типу конкретной записи: неизмерительные операции получают
`[ОК]`/`[ERR]`, а модели с `IsMeasurement = true` — `[НОРМА]`/`[БРАК]`.
`MeasurementMessageBuilder` и `MeasurementMessages` устанавливают измерительный признак;
equipment/self-test builders оставляют его выключенным. Префикс не хранится в общем static-состоянии,
поэтому параллельные и последовательно созданные сообщения разных типов не влияют друг на друга.
`ProtocolModel` при нормализации удаляет обе пары префиксов, чтобы не дублировать их в заключении.

Фиксированные задержки оборудования объявляются через `AppDelays` и `DelayModel` в
`Ask.Core/Shared/Metadata/Static/Delays/`. При первой инициализации `AppDelays` сервис
`DelaySettingsFileService` читает `Settings/delaySettings.yaml` через `YamlService<DelaySettings>`.
Отсутствующий или пустой файл записывается с дефолтами: задержка ППУ после испытания — 100 мс,
МКР перед командой — 20 мс, после команды — 20 мс. `ModuleRelayControlDelays` пока не подключён
к runtime-пути МКР. Административный `DelaySettingsControl` сохраняет изменения через
`AppDelays.SaveAndApply`: сначала перезаписывается YAML, затем обновляются существующие
`DelayModel` текущего процесса без перезапуска приложения. Вывод применяемых задержек проходит
единым путём:

```text
ExecutionMessages.PublishDelayAsync(DelayModel, IMessageOutputService)
→ DelayModel.Delay <= 0: выход без сообщения и ожидания
→ DeviceDisplayConfig.GetDelayMessagesVisibility()
  → true: ExecutionMessageBuilder.BuildDelayMessage
    → ExecutionMessagePublisher.PublishAsync
    → MessagePublisher.PublishAsync
    → IMessageOutputService.ShowMessageAsync
  → false: публикация пропускается
→ Task.Delay(DelayModel.Delay) выполняется независимо от видимости сообщения
```

Сообщение формируется одной строкой в миллисекундах: `<DelayModel.Name> <DelayModel.Delay>мс`.
Флаг `DeviceDisplaySettingsDto.ShowDelayMessages` хранится в SQLite, изменяется карточкой
`Сообщения о задержках` в `DeviceDisplaySettingsControl` и применяется к static-модели
`DeviceDisplayConfig` сразу при сохранении настроек. Миграция `AddShowDelayMessages` задаёт
`true` для существующих баз, сохраняя прежнее поведение. Значение также попадает в
`ExecutionProtocolEnvironmentSnapshot` как `Оборудование.Сообщения о задержках`.
Startup-инициализатор дополнительно вызывает
`DatabaseInitializationService.EnsureDeviceDisplayDelayMessagesColumnAsync` до `EnsureDefaultDataAsync`:
это восстанавливает колонку с `DEFAULT 1`, если миграция отсутствует в частичной сборке
или уже отмечена применённой при неполной схеме.

Форматы:

- `.asktrace` — записи хода выполнения;
- `.askresult` — итог обычной проверки;
- `.askreport` — итог программы контроля.

`ExecutionProtocolHistoryService.SaveInspectionAsync` выбирает `.askreport` для
`CheckType.ControlProgram`, иначе `.askresult`, и старается использовать basename
соответствующего `.asktrace`. Каталог истории:
`Path.GetFullPath(Path.Combine("..", FileLocations.DataSaveDirectory))`.

Structured `.asktrace` message metadata is decoded for every role and supplies invisible segment
markers for header/message/time highlighting; only the readable `ROOT` diagnostic expansion is
role-restricted. New trace entries persist exact message/time offsets instead of deriving segment
boundaries from punctuation. Both `Ask.UI/Controls/TextEditorControl/TextEditorUI.xaml.cs` and the
legacy `UI/Controls/TextEditorControl/TextEditorUI.xaml.cs` bind named `MKI_PROTOCOL.xshd` colors
to the current WPF resources used by `ProtocolListBoxUI.ApplyThemeColors`, including custom themes.

Current structured traces also contain `#ASKM_MESSAGE_V2#` snapshots represented by
`ExecutionProtocolMessageSnapshot`. On open, `FileOpenService` and `MainWindow/Services/FileService`
call `ExecutionProtocolDiagnosticFormatter.TryRestoreMessages`; successful restoration is rendered
by `SavedExecutionProtocolUI` through the production `ProtocolListBoxUI` templates and grouping.
Legacy traces without V2 snapshots are converted line-by-line by
`ExecutionProtocolDiagnosticFormatter.RestoreLegacyMessages` and rendered in the same read-only
`ProtocolListBoxUI`; since the legacy format contains no structured status/group metadata, those
lines are restored as `Info` while preserving their complete text and blank-line layout.
При восстановлении V3 `ExecutionProtocolDiagnosticFormatter.TryRestoreCompressedProtocol`
размещает сначала сообщение с индексом `i`, затем логи `BeforeMessage == i`:
это логи, накопленные **до** этой записи в исходной хронологии. `ProtocolListBoxUI.AppendVisibleMessage`
прикрепляет следующие за сообщением модели `[ЛОГ ROOT]` к его `ProtocolDisplayItem.ServiceLogs`.
Таким образом, под записью ROOT показывает предшествовавшие ей логи, а не логи следующей записи.
Порядок логов внутри блока сохраняется; сбор и формат хранения V3 не изменены.
Логи до первой записи принадлежат первой записи, снимок окружения остаётся отдельным элементом.
Для логов после последней записи (`BeforeMessage == Messages.Count`) восстановление создаёт
отдельную диагностическую строку «Логи после последней записи протокола» с собственным блоком.
Блоки по умолчанию скрыты (`AreServiceLogsExpanded == false`); Root раскрывает их шевроном
у диагностической строки. Сворачивание команды действует дополнительно на её строки.
Раскрытый блок отображает `Ask.UI/Components/ProtocolListBox/ProtocolServiceLogsBox.cs`
(read-only `RichTextBox`): `ServiceLogText → LogText → CreateParagraph` окрашивает только
метку уровня и точку перед записью, сохраняя нейтральный цвет текста и многострочные исключения.
Палитра соответствует `ConsoleUI/ConsoleLogic/ConsoleTextManager.ParseColor`:
Error/Exception — OrangeRed, Warning — Goldenrod, Debug — Gray, Information — LightGray.
Документ создаётся при раскрытии блока; Ctrl+A/C обрабатывает сам редактор журнала,
а не внешний список протокола. Формат хранения и привязка логов к записям не изменяются.
`ProtocolDisplayItem.AddServiceLog` всегда дополняет ServiceLogs, но уведомляет
привязку ServiceLogText только для раскрытого блока. При раскрытии setter
AreServiceLogsExpanded сначала уведомляет ServiceLogText, затем видимость блока,
поэтому LogText получает все накопленные записи до отрисовки. Прямое чтение
ServiceLogText всегда формирует полный актуальный текст. HasServiceLogs уведомляется
при появлении первой записи. Это устраняет повторный string.Join всей накопленной
истории для каждого скрытого сообщения; открытый блок обновляется после каждой записи.

New saves use `#ASKM_PROTOCOL_V3_BR#`: `ExecutionProtocolHistoryService.SaveAsync` delegates to
`ExecutionProtocolDiagnosticFormatter.FormatProtocolForStorage`, which writes readable protocol
lines plus one Base64-encoded Brotli block containing the environment and the complete snapshot
array. Readers remain backward-compatible with V2 per-message snapshots, V1 diagnostics and
pre-structured text traces.

При открытии `.asktrace` `ExecutionProtocolDiagnosticFormatter.PrepareForDisplay`
загрузка и расшифровка выполняются в фоне с `UI/Components/ProgressWindow.xaml`;
для `.askresult/.askreport` тот же индикатор оборачивает чтение связанной пары в
`MainWindow/Services/FileService.OpenLinkedResultProtocol`.
скрывает служебные записи для обычных ролей и раскрывает источник вызова и атрибуты
сообщения для `Root`. Старые текстовые протоколы открываются без преобразования.
Перед сохранением `ActionExecutor.FinalizeAsync` формирует через
`ExecutionProtocolEnvironmentSnapshotFactory` root-снимок настроек выполнения,
протокола и отображения оборудования, версии/роли/режима и устройств, фактически
зарегистрированных в `EquipmentUsageSession`; снимок сохраняется первой скрытой
записью `.asktrace` и раскрывается в начале документа только для `Root`.
`ApplicationVersion` снимка содержит полный `ApplicationBuildInfo.BuildIdentifier`.
При сохранении `.askresult/.askreport` `ExecutionProtocolHistoryService.SaveInspectionAsync`
добавляет видимые строки версии и Git-ревизии перед текстом итогового протокола.

Ручной экспорт PDF: `RunControl.DocumentActionPanel` → `PdfProtocolGenerator.ExportProtocolToPdf`
→ SaveFileDialog → существующий MigraDoc renderer с настройками шрифта печати.

Также панели execution/inspection в `ProtocolUI` экспортируют `.asktrace/.askresult`:
`FileInteractionEvents.ExportProtocolPdf` → подписка `MainWindow/Services/FileService`
→ `PdfProtocolGenerator.ExportProtocolToPdf`. Имя берётся из сохранённого пути соответствующего протокола.
`SavedExecutionProtocolUI.FilePath` включает панель печати/PDF для открытого `.asktrace`
и связанного trace в `SavedProtocolPairUI`; `FileOpenService` и `OpenLinkedResultProtocol`
передают исходный путь. Выводится восстановленный текст сообщений через
`ExecutionProtocolLineFormatter`, а не служебный формат хранения V2/V3.
Кнопка экспорта расположена между папкой и печатью; кнопки занимают Auto-колонки.
Имя PDF по умолчанию берётся из `ProtocolUI.InspectionProtocolFilePath` — фактического
пути сохранённого итогового протокола текущего выполнения; расширение заменяется на `.pdf`.
При открытии сохранённого `.askreport/.askresult` `SavedProtocolPairUI` показывает над итогом
панель печати (`PrintOperationNotificationService`) и экспорта. Событие `ExportPdfRequested`
обрабатывается в `MainWindow/Services/FileService.OpenLinkedResultProtocol` тем же PDF generator.
В новых текстовых итоговых отчётах (отдельный файл и запись архива) хранится только функциональная «Версия ПО». Идентификатор сборки остаётся в диагностике и метаданных архива.
`ProtocolOutputText.Prepare` удаляет строки «Версия ПО:» и «Ревизия ПО:» из текста
печати (`PrintUtility`, `TextPrintHelper`) и обоих PDF generators для всех ролей, кроме Root.
Сохранённые протоколы и текст на экране не меняются. PDF generators переводят размер
шрифта из WPF DIP в пункты PDF (× 72/96), уменьшая прежний размер на 25%.

Автопечать:

```text
ExecutionFinalizer
→ ProtocolCompletionService.PrintIfRequired
→ only CheckType != ControlProgram
→ ProtocolConfig.GetPrintProtocol()
→ PrintUtility.PrintProtocol(messages)
```

Для программы контроля `KscCommandExecutor.GetProtocol` заполняет базовые поля `ProtocolModel` и
при включенной печати или формировании протокола программы контроля запрашивает дополнительные данные:

```text
KscCommandExecutor.GetProtocol
→ ProtocolConfig.ShouldShowProtocolInfoDialog()
→ AutoPrintProtocol || ShowProtocolInSoftware
├─ false → ветка итогового report не запускается
└─ true → FileInteractionEventAdapter.RaiseGetProtocolInfo
   → MainWindow.Services.FileService.OnGetProtocolInfo
   → ProtocolInfoWindow.ShowDialog
   → FileInteractionEventAdapter.RaiseProtocolInfoClose
   → KscCommandExecutor.OnProtocolInfoClosing
   → FileInteractionEventAdapter.RaiseViewProtocol
   → MainWindow.Services.FileService.ViewProtocol
   → UI.Services.ProtocolManager.ProtocolService.ViewProtocol
      ├─ !ShowProtocolInSoftware → ExportProtocolAsPdf
      └─ AutoPrintProtocol → PrintUtility.PrintProtocol(protocol, protocolText)
```

`ProtocolConfig.ShouldShowProtocolInfoDialog()` — единая точка решения для окна ввода данных. При отключенных
настройках не запускаются ни окно, ни последующая цепочка итогового report. Ручные print
buttons в `Ask.UI/Controls/ProtocolNew/ProtocolUI.xaml.cs` печатают execution или inspection text без этой проверки.

#### Files

- `Ask.UI/Controls/ProtocolNew/ProtocolUI.cs`
- `Ask.UI/Controls/ProtocolNew/ProtocolUI.xaml.cs`
- `Ask.UI/Features/ProtocolNew/Protocol/`
- `Ask.Core/Services/Protocols/ExecutionProtocolHistoryService.cs`
- `Ask.Core/Services/Protocols/ExecutionProtocolDiagnosticFormatter.cs`
- `Ask.Core/Services/Protocols/ExecutionProtocolEnvironmentSnapshot.cs`
- `Ask.UI/Features/ProtocolNew/Protocol/ExecutionProtocolEnvironmentSnapshotFactory.cs`
- `Ask.Core/Shared/Metadata/Static/ProtocolFileExtensions.cs`

### Archive and legacy file conversion

При сохранении результата трансляции `ArchiveSaveService` использует штатное
`MessageBoxCustom` для подтверждения замены одноимённой записи. `GeneratedArchiveFileSave`
меняет рабочую копию архива и публикует её только после подтверждения и проверки;
отказ не меняет исходный архив. Окно выбора `ArchiveSaveTargetPickerControl` использует
общие ресурсы светлой и тёмной тем архива, показывает имя сохраняемого файла
и при открытии ставит фокус на выбранный архив (↑/↓, Enter, Esc).

`ArchivePreviewLayout` сохраняет пропорцию списка файлов и предпросмотра в
`UiLayouts` с ключом `("archive-preview", роль)`. `ArchiveControl` сохраняет её
после сдвига разделителя и восстанавливает при показе предпросмотра. Настройка
общая для обычных архивов и архивов на проверке, независима от раскладки исполнителя.

Перепроверка всего пакета в «Архивах на проверке» повторно транслирует все
`.pk/.pkw` из каталога. При наличии права создания архива и отсутствии ошибок
`ReviewedArchivePublisher` собирает и проверяет `.apkw` во временном каталоге,
затем публикует его без перезаписи одноимённого файла. Вложенные `.opkw` содержат
исходный текст в UTF-8 без служебной шапки с ошибками, а не отчёт транслятора.
Шифруется архив `.apkw`; программы `.opkw` открываются только для чтения.
Исходный каталог сохраняется
в `Archives/ConversionReviewPublished` только после публикации. Перепроверка одного
файла меняет его статус, но не публикует весь пакет. Зелёная кнопка «Трансляция»
у выбранного файла со статусом «ОК» открывает штатный транслятор без запуска
исполнителя и не изменяет файлы очереди проверки. Меню «Выполнение» и горячие клавиши
используют тот же выбранный файл: «Запуск» транслирует его заново и передаёт
конкретный результат исполнителю.

«Открыть архив» только открывает рабочую вкладку. Импорт из меню «Архив» и
контекстного меню дерева использует один сценарий: APKW импортируется через
ArchiveTransferService, APK проходит через существующий конвертер «APK в APKW».
Результат конвертации открывается в «Архиве», ошибки проверки — в архиве на
проверке, если он был создан.

ROOT-вкладка «Администратор → Автотесты» находится в MainWindow/Views/AutoTests.
Слева — дерево команд и сценариев со статусом и запуском каждого теста; справа — исходник с подсветкой PK/PKW над ожидаемым и фактическим результатом.
Категория «Трансляция» хранит один ZIP-контейнер APKTT на команду в
- APKTT v6: для ОК сравниваются учётные поля и связанные изменения ОПК/КД, для СП — строки описания схемы. Пояснение сценария хранится отдельно от эталона. Архивы v1–v5 читаются без миграции.
- APKTT v7: для ЦУ сравниваются текст по строкам, флаг «Д», тип сообщения и метка непосредственно следующего УП для ответа «Нет». Сценарии не запускают диалоги, переходы и аппаратуру.
- APKTT v8: для ВШ сравниваются метка, источник и отсортированные номера стоек по структурам (с повторами). Профиль: РМ без БД, шасси 1/2, стойки 2/3. Автоматическая 2Ш без разрешения оборудования. Разводка БК внутри КШ не представлена в модели. Чтение v1–7 сохранено.
- APKTT v9 (чтение v1–8 сохранено): ВИ сравнивает операцию, Б, ПИНТ, шасси/устройство, В и А (G29 invariant), полярность шин. CreateViRegressionAnalyzer подставляет профили РМ/ВШ и ПИНТ 4 (АВ2–4), 7 (АВ3, смещённый шаг), 8 (неоднозначный). Порядок стабилизации в модели не представлен.
- APKTT v10 (чтение v1–9 сохранено): ИЕ сравнивает метку, ключи, единицу, обе границы в нФ и логические точки схемы в порядке групп и цепей. CreateIeRegressionAnalyzer использует профили РМ/ВШ и предполагает наличие измерителя без обращения к FastMeters; диапазон из штатных метаданных. БК и выдержка не представлены в модели.
- APKTT v11 (чтение v1–10 сохранено): КС и ПР используют CreateResistanceRegressionAnalyzer с профилями РМ/ВШ без запроса FastMeters. Сравниваются границы в омах, ключи, порядок логических точек и цепей; для ПР отдельно номинал и сообщение/разобщение. После #1255 выдержка в исходной ПР запрещена и не формирует поле для допустимой модели. Числа сравниваются с 15 значащими цифрами, без артефактов двоичного представления.
- APKTT v12 (чтение v1–11 сохранено): КЦ сравнивает метку, физическую строку, последнюю позицию среди исходных моделей и связанную ОК (метку, строку, обозначение). Для лишних параметров эталон ожидает диагностику по архивным примерам, а текущий парсер может их игнорировать. Профиль РМ/ВШ, без выполнения программы.
- APKTT v13 (чтение v1–12 сохранено): НЭ сравнивает метку, ключи, границы и рабочее напряжение отдельно, сохранённый ток и порядок логических точек. Знак каждой цепи определяется по ссылке на неё, включая цепи без знака. Профили РМ/ВШ, без исполнения.
- APKTT v14 (чтение v1–13 сохранено): ОС и СК сравниваются по метке и строке; для СК также ключи и список шин в порядке модели (с повторами). РМ/ВШ фиксированы; диагностируется совместимость СК с 2Ш без исполнения.
- APKTT v15 (чтение v1–14 сохранено): ПТ/ОТ сравнивают метку, ключи, выдержку в секундах для обеих команд (поле «Выдержка, с» после #1255) и логические точки внутри каждой шины. Профили РМ/ВШ; коммутация и задержки не выполняются.
- APKTT v16 (чтение v1–15 сохранено): ПЭ выбирается по происхождению модели из её парсера (ссылка на модель), сравнивается модель ПР после перевода. ЭТ сравнивает границы, кабель, ток и схему; после #1255 её выдержка запрещена и не захватывается как числовое поле. Профили РМ/ВШ/ПЭ/ПР без FastMeters; без выполнения.
- APKTT v17 (чтение v1–16 сохранено): `VshAutotestProfiles` поддерживает синтетические снимки ВШ; именованный профиль `explicit-points-v1` для ПТ/ОТ содержит МКР 1.1/1.2 с AB1/AB2 по 100 точек. `TranslationTestCatalog.CaptureBusPoints` для указанного профиля сравнивает прежние логические поля и `Шина A2: машинные адреса` и аналогичные поля. Без профиля дополнительные поля машинных адресов не добавляются; контракт выдержки в секундах действует независимо от профиля. Изолированный `AnalyzeSource` разрешает оборудование из профиля, без рабочей БД и аппаратных команд.
Bin/Archives/AutoTestsTranslation. TranslationTestCatalog хранит UTF-8 исходники
в cases/<id>.pkw и версионированный манифест с ожидаемыми диагностическими
кодами, строками и уровнями. Для СИ версия 2 дополнительно сравнивает снимки
параметров и схем, используя фиксированный профиль напряжения IR без доступа
к настройкам реального прибора. Версия 3 добавляет для ПИ сравнение модели
прочности и вложенной стадии СИ, включая порядок вариантов напряжения
и отсутствие выбранного напряжения до подтверждения оператором.
Версия 4 добавляет снимки БП: номер, операнд, строку и мнемонику цели,
направление перехода. Версия 5 добавляет для УП цель, найденную при трансляции,
и возможную цель при поиске номера в исполнителе. Проверка не запускает
исполнение переходов. Версии APKTT 1–17 поддерживаются.
После #1255 чтение форматов сохранено, но затронутые сравнения эталонов
изменены намеренно: СИ/ПИ и ПТ/ОТ используют секунды, ПР/КС/ЭТ/ПЭ
диагностируют выдержку как неподдерживаемую. Исторические эталоны с
ожидаемыми миллисекундами ОТ или ранее допущенной выдержкой ПР/ЭТ требуют
проверки в новой семантике; автоматическая миграция ожидаемых значений
не выполняется. Неизменённые сценарии сохраняют свои эталоны.
Старые APKW не открываются как тестовые наборы.
Прогон использует изолированный AnalyzeSource без запуска программы контроля;
отсутствующий эталон не засчитывается как успех. Запись эталона отдельная,
с подтверждением; пакет заменяется только после успешной записи временного файла.

APK/APKW archive UI находится в `Ask.UI/Features/Archive`. Форматные операции:
`Ask.Core/Services/FileFormats/Apk/`, `Opk/`; shell conversion commands —
`MainWindow/Services/Conversion/`. Архивные permissions/integrity/logging/operation
services зарегистрированы singleton в startup. `ArchiveControl` выполняет I/O и
проверки вне UI thread через `Task.Run`.

### Support and diagnostics

<a id="release-notes-catalog"></a>
#### Каталог истории выпусков

Дополнения ROOT: `ReleaseNotesModel.RootChanges` — необязательный JSON-массив
`rootChanges`, по умолчанию пустой. `ReleaseNotesReader.Validate` проверяет записи
`changes.Concat(rootChanges)` с общей уникальностью ID; null недопустим.
`HelpServer` передаёт текущую роль из `RoleAuthorizationConfig.CurrentRole` в renderer.
`ReleaseNotesHtmlRenderer.Render → AppendChanges(changes)` для всех;
только при `role == nameof(RoleType.Root)` дополнительно `AppendChanges(rootChanges)`
в блоке «Для разработчиков». Другие роли (включая Developer) не получают эти тексты
и ссылки в HTML и поисковый индекс. Общие title/summary остаются публичными.
JSON поставляются всем: это фильтрация отображения, не ограничение доступа к файлам.
`HelpBrowserWindow` подписывается на `ConsoleAccessChanged` и при изменении роли
закрывается через Dispatcher: уничтожаются WebView2 и индекс поиска старой роли.
Closed снимает подписку; следующее открытие создаёт окно с актуальной ролью.
Учёт просмотра остаётся по роли/версии, без отдельных отметок для rootChanges.


`Ask.Support/ReleaseNotes/` содержит независимый от UI и запуска HTTP-сервера слой:
`ReleaseNotesModel` (schemaVersion, version, releaseDate, title, summary, changes),
`ReleaseChangeModel` (id, category, title, description, helpKey) и enum
`ReleaseChangeCategory` (Added/Changed/Fixed/Removed/Important/KnownIssue).
JSON использует camelCase; дата — ISO `yyyy-MM-dd`, версия — три неотрицательных
целых компонента без ведущих нулей. Title/summary/helpKey необязательны.

```text
TestConsole: аргумент release-notes [каталог] или пункт меню 23
→ ReleaseNotesDebug.RunAsync
→ new ReleaseNotesReader().ReadDirectoryAsync(directory, cancellationToken)
→ Directory.EnumerateFiles("*.json", верхний уровень)
→ File.OpenRead → JsonSerializer.DeserializeAsync<ReleaseNotesModel>
→ проверка schemaVersion == 1, обязательных полей, версии и имени файла,
  даты, непустого changes и уникальных id внутри выпуска
→ проверка уникальности версий каталога → числовая сортировка Version по убыванию
→ IReadOnlyList<ReleaseNotesModel> → консольный вывод
```

Неизвестные JSON-поля, неизвестные/числовые категории и отсутствующие required-поля
отклоняются. Ошибка JSON/валидации — `InvalidDataException` с путём исходного файла;
I/O и отмена распространяются вызывающему коду. Пустой каталог возвращает пустой список,
отсутствующий каталог — ошибку. Консоль выводит ошибки чтения/доступа и возвращает код 1.
Production-каталог `Ask.Support/AppHelp/releases/*.json` копируется в output/publish
и должен храниться в Git: `.gitignore` явно исключает этот каталог из общего
правила `[Rr]eleases/`, иначе локальные проверки проходят, но CI получает HTTP 500.
Каталог в output/publish доступен
как `AppHelp/releases/`; содержит 1.1.0 (разница с origin/main 1.0.0, дата 2026-10-21).
Проверка: `TestConsole release-notes Ask.Support/AppHelp/releases` из корня репозитория.
`SettingsViewModel.HelpOpenReleaseNotesCommand → SettingsService.HelpOpenReleaseNotes
→ HelpProvider.ShowHelp("ReleaseNotes") → HelpViewerWindow → HelpServer.EnsureStarted`
открывает `/ru/index.html?cmd=ReleaseNotes`; для этого раздела язык явно русский
(переводов содержания пока нет). Дерево `AppHelp/ru/index.html` содержит узел
`ReleaseNotes` → `Content/ReleaseNotes.html`. Middleware `HelpServer` читает каталог
через `ReleaseNotesReader` на запрос и возвращает `ReleaseNotesHtmlRenderer.Render`
как HTML UTF-8 с no-store; HTML не записывается на диск. Текст/атрибуты экранируются,
helpKey использует `data-nav → internal-links.js → mki:navigate` существующей справки.
Последний выпуск раскрыт, старые свёрнуты через details/summary; scripts.js
пересчитывает высоту iframe на toggle. Цвета тем наследуются от content.css и shell.
Ошибка I/O/формата каталога → лог + HTTP 500 с сообщением на странице, без отказа
остальной справки. DI-регистрации и автоматических уведомлений пока нет.

Кнопка главного пустого экрана реализована в
`Ask.UI/Features/ReleaseNotes/Views/ReleaseNotesPrompt.xaml(.cs)`; legacy
`UI/Controls/EmptyWorkspace/EmptyWorkspaceView.xaml` только размещает её по центру снизу.
Текст использует `ApplicationBuildInfo.Current.Version`. Loaded/смена роли (существующее
`SystemStateEvents.ConsoleAccessChanged`, всегда публикуемое RoleApplicationConfigurator)/
Changed хранилища → фоновая проверка наличия текущей версии в каталоге и HasViewed →
кнопка видна только до просмотра текущей ролью. Unloaded снимает обе подписки;
счётчик запросов отбрасывает устаревшие результаты. Тематические brushes и Manrope
унаследованы от пустого экрана, предусмотрен клавиатурный focus.

Просмотр учитывается после отображения страницы, а не по клику или GET сервера:
`ReleaseNotesHtmlRenderer.Render(releases, role)` фиксирует роль в data-role и версии
в data-version → `AppHelp/release-notes.js` после загрузки/раскрытия details при видимом
документе → POST `/api/release-notes/viewed` → сверка роли с CurrentRole и версии с каталогом
→ Task.Run → `ReleaseNotesReadStateStore.Default.MarkViewed` → Changed → Dispatcher кнопки.
Фоновый fetch для индекса поиска справки не исполняет скрипт и не ставит отметку.
Поиск/кнопка/меню/дерево справки используют одну страницу и один поток отметок.
Смена роли во время загрузки отклоняет прежний POST (409); неизвестная версия — 400.
Хранилище `%LocalAppData%/AskMkiM/ReleaseNotes/state.json` содержит словарь роль →
множество просмотренных версий, отдельно для Windows-пользователя; не содержит текстов
выпусков. Межпроцессный Mutex по пути (5 с) защищает read-modify-write, временный файл
заменяется через File.Move. Повторный просмотр идемпотентен. Повреждённый файл не
перезаписывается, ошибка логируется. Обновление приложения не сбрасывает отметки;
новая версия и другая роль требуют собственного просмотра. Раздел справки доступен всегда.

Для root меню Admin содержит `ResetReleaseNotesViewCommand` →
`AdminServices.ResetReleaseNotesViewAsync` (явная проверка CurrentRole == Root) →
Task.Run → `ReleaseNotesReadStateStore.Default.ResetViewed("Root", ApplicationBuildInfo.Current.Version)`
→ атомарное удаление одной отметки → Changed → кнопка снова видна без перезапуска.
Другие роли и версии сохраняются. Результат/ошибка показываются NotificationHostService.
Без аргумента каталога и по Enter в пункте 23 консоль читает `AppHelp/releases/`
относительно `AppContext.BaseDirectory`. `TestConsole/ReleaseNotesSamples/*.json`
можно передать явно: это демонстрационные данные, не фактический релиз 1.0.0.
Тесты: `Ask.UI.UnitTests/Services/ReleaseNotes/ReleaseNotesReaderTests.cs`.

Справка:

Оформление HTML-справки: `Ask.Support/AppHelp/content.css` задаёт общие semantic
CSS-переменные светлой/тёмной темы, типографику статей, таблиц, примечаний и примеров;
`shell.css` использует те же переменные для оболочки `ru/index.html`.
Темы переключаются существующим `scripts.js.applyTheme` и передаются в iframe.
Хост: `HelpViewerWindow` сохраняет статические Load/Show/Close/LoadAndShow и `_IsClose`,
маршрутизирует вызовы в Dispatcher приложения и держит единственный `HelpBrowserWindow`.
Окно modeless: Show не блокирует основной интерфейс; повторное открытие активирует
существующее окно, включая восстановление из Minimized. Closed освобождает singleton.
`HelpBrowserWindow.xaml(.cs)` — WPF WindowStyle=None + WindowChrome с resize border
и caption hit testing: перетаскивание, double-click, системное меню и стандартные
команды сворачивания/разворачивания/восстановления; без AllowsTransparency.
В Normal корневой Border (BorderThickness=1 + Padding=5) резервирует 6 DIP
под ResizeBorderThickness WindowChrome: дочернее HWND WebView2 не перекрывает
resize hit testing боковых и нижнего краёв. В Maximized border/padding обнуляются.
`Ask.Support/Styles/WindowActionButtons.xaml` — общий `WindowActionButtonStyle`,
вынесенный из MainWindow.xaml без изменения его template/анимаций. Главный shell
подключает этот словарь, справка использует BasedOn с собственными тематическими
brushes, размерами caption и keyboard focus. `WindowActionIcons.xaml` хранит общие
геометрии SemiIconMinus/Maximize/Restore/Close; четыре существующих Window*Icon
в Ask.UI подключают этот же словарь, сохраняя свои hover storyboards.
Справка использует геометрии в Viewbox 14×14; StateChanged выбирает Maximize/Restore.
Лицензия Semi.Avalonia сохранена в Styles и копируется в output/publish.
Loaded → CoreWebView2Environment.CreateAsync → EnsureCoreWebView2Async → последний
pending URL. Закрытие во время await проверяется до обращения к браузеру;
Closed → WebView2.Dispose. Ошибка инициализации логируется и отображается в окне.
Профиль браузера: `%LocalAppData%/AskMkiM/Help/WebView2`; требуется установленный
Microsoft Edge WebView2 Runtime. Старый профиль Photino автоматически не переносится.
`applyTheme → chrome.webview.postMessage({type:'mki:theme', theme})` →
`HelpBrowserWindow.OnWebMessage` проверяет origin локального HelpServer и формат →
ApplyTheme обновляет brushes шапки. Начальная шапка учитывает ThemeSettings,
затем следует независимой теме справки. Внешние http/https/mailto/tel ссылки
передаются системному приложению; локальные страницы остаются внутри WebView2,
NewWindowRequested обрабатывается тем же маршрутом. Photino.NET больше не используется.
Кнопка темы использует локальный SVG-renderer `vendor/lottie/lottie_light.min.js`
(lottie-web 5.13.0, MIT) и `assets/theme-toggle/dark-theme.js` (Paras, Lottie Simple License;
лицензии поставляются рядом). JSON обёрнут в JS для работы без fetch также через file://.
`updateThemeButton`: кадр 0 — тёмная тема, 22 — светлая; переходы идут к 22 либо 0/43
из текущего абсолютного кадра, без loop/autoplay; после complete фиксируется состояние.
Начальная загрузка и prefers-reduced-motion устанавливают кадр без анимации;
изменение этой настройки останавливает воспроизведение. Без проигрывателя остаётся
текстовый символ темы и работоспособная native button. Оба ресурса копируются в output/publish.
Навигация сохраняет дерево, поиск по названию/содержимому, закладки и переходы;
Содержимое статей и дерево разделов перенесены из предоставленного пользователем
каталога AppHelp (2026-11-02); оболочка, CSS, JavaScript, изображения и каталог
выпусков сохранены из репозитория. Раздел ReleaseNotes остаётся первым узлом
и обслуживается динамически. Пути дерева к существующим архивным статьям
направлены в `ru/Conservation/`, остальные — в `ru/Content/`.
`FuncReplace` → `AppHelp/ru/Content/MainMenuChapter/TabFileChapter/FuncReplacePart.html`
включён в output/publish через Ask.Support.csproj. Страница `FuncComparePart.html`
сохранена на диске, но в импортированном дереве узла FuncCompare нет.
Импортированные статьи не считаются проверенными по production-коду;
статус data-reviewed сохранён только у ReleaseNotes.
Редакционный статус статей задан в узлах `AppHelp/ru/index.html`:
`data-reviewed="true"` означает полную проверку и переработку. Статус хранится
как редакционные метаданные; значки, tooltip и aria-description статуса
не отображаются в интерфейсе справки. Открытие статьи не меняет статус;
поиск, закладки и breadcrumbs используют прежний текст заголовка без значка.
Папка имеет собственный статус независимо от дочерних статей. После полного
обновления статьи агент меняет атрибут её узла; частичная переработка сохраняет отметку.

`scripts.js.buildBreadcrumb` строит nav/ol с настоящими ссылками предков:
обычный click/Enter → showTab(menu) → loadPage(id), модифицированный click сохраняет
обычное поведение ссылки. Текущая статья — span с aria-current=page; предки без
data-src остаются текстом. DOM строится через textContent. Панель переносит элементы
по ширине окна. SVG-кнопки prev/next сохраняют порядок pageOrder и disabled на границах;
подсказки содержат название соседней страницы. Закладка синхронизирует active,
aria-pressed, title и aria-label («Добавить в закладки»/«Удалить из закладок»).
Hover стрелок учитывает prefers-reduced-motion, клавиатурный focus остаётся видимым.
вкладки и очистка поиска — native HTML buttons. Разделитель меняет flex-basis
навигации. Поле поиска постоянно расположено над вкладками «Разделы»/«Закладки»;
фокус/ввод показывает существующую панель результатов с режимами и параметрами поиска.
Ctrl+K фокусирует поле из оболочки и статьи iframe. Разделитель меняет flex-basis
навигации мышью либо ArrowLeft/ArrowRight; ширина ограничена минимумом и половиной окна.
Минимум читается из актуального CSS `min-width` (включая media query).
`pointerdown → setPointerCapture → pointermove → setNavigationWidth` использует
смещение от начальной ширины; `pointerup/pointercancel/lostpointercapture/blur`
завершают drag через `finishResize`. На время drag iframe не принимает указатель;
после завершения снимаются CSS-класс и pointer capture, вызывается `fitFrame`.
`scripts.js`: load iframe → disconnect предыдущего ResizeObserver → наблюдение body
статьи → fitFrame; resize окна/разделителя и загрузка изображений также пересчитывают
высоту iframe. Вертикальная прокрутка статьи остаётся на `.content-area`, широкие
таблицы и pre прокручиваются локально. Содержимое и идентификаторы разделов сохранены.

```text
PreStartupInitializer.InitializeHelpServer
→ HelpServer.EnsureStarted
→ Host.CreateDefaultBuilder + Kestrel/static files
→ Ask.Support/AppHelp
F1 → HelpProvider → HelpViewerWindow → HelpBrowserWindow (WPF/WebView2)
```

Оболочка `AppHelp/ru/index.html` содержит левую панель навигации (вкладки «Меню»,
«Поиск», «Закладки») и правую область содержимого. Кнопка `sidebar-toggle` в
шапке переключает класс `main-content.sidebar-collapsed`: левая панель и разделитель
скрываются, а правая область занимает всю ширину; повторное нажатие восстанавливает
панель. Состояние `mki-help-sidebar-collapsed` хранится в `localStorage` и обновляет
`aria-expanded`/подпись кнопки.
Изображения в загруженном `content-frame` обрабатываются делегированным `dblclick`:
исходный `src` (с разрешением относительно base URI iframe) открывается в
родительском lightbox без ограничений размера, поэтому доступно прокручивание
изображения в оригинальном разрешении.
Ссылка «Закрыть просмотр (Esc)» и клавиша Escape закрывают lightbox.

Дерево `AppHelp/ru/index.html` отражает верхний уровень меню из
`MainWindow/MainWindow.xaml`: `TabFile` и `TabArchive` представлены отдельными
темами. Команды меню `ArchiveMenu` маршрутизируются по своим `HelpProvider.HelpKey`
на страницы открытия, создания, экспорта и импорта архивов; значение ключа
совпадает с `id` соответствующего узла дерева.

Диагностика: `IssueTableControl` → `DiagnosticCodeToTagConverter` →
`HelpProvider.ShowHelp` передаёт для `IDisplayIssue` строку `CodeString`
(имя поля enum, например `Gen_FirstMustBeOk`). Плоский каталог кодов находится
под `ErrorList` в `AppHelp/ru/index.html`; `id` сохраняет тег `GEN001`,
а `data-aliases` задаёт альтернативные ключи. `scripts.js.resolvePageId`
сначала ищет точный `id`, затем alias без учёта регистра; разрешение используется
для URL `?cmd=` и `navigation-api.js.navigateTo`. Поиск по названиям учитывает
aliases. Ключи исключённых из дерева групп и неформируемых кодов ведут на
обзор `ErrorList`; прежние HTML-файлы остаются в поставке. Описания сверяются
с `Ask.Core/Services/Errors/Translation/`, непосредственными присваиваниями
кодов и вызовами `IPointError` в алгоритмах `Ask.Engine`.

Crash diagnostics:

#### Crash diagnostics flow

`Ask.Diagnostics/Services/CrashReportPolicy.cs` фильтрует ожидаемые
`DeviceNoResponseException` до постановки auto-report в очередь, в
`ExceptionDiagnosticReporter.ReportAsync` и в `App.CreateCrashPackage` (включая
fallback `SaveFatalInfo`). Для них не создаётся crash package и не вызывается
уведомление о сохранении отчёта; обычные логи и сообщения протокола сохраняются.
Вложенные `AggregateException`, состоящие только из отсутствия ответа, также
пропускаются. Смешанная группа с непредвиденной ошибкой требует отчёта; другие
типы исключений не исключаются по наличию `InnerException`.

```text
DispatcherUnhandledException / AppDomain.UnhandledException /
TaskScheduler.UnobservedTaskException / LoggerUtility.ExceptionLogged
→ IExceptionDiagnosticReporter or App.CreateCrashPackage
→ CrashPackageService
→ ICrashDataCollector collection
→ exception, caller artifacts, screenshot, command history, device state,
  config, logs, system info and metadata
→ Bin/CrashReports
→ NotificationHostService
```

`PreStartupInitializer.Initialize` первым диагностическим сообщением записывает
`ApplicationBuildInfo.ToDiagnosticString()` и создаёт рядом с EXE
`build-manifest.json`. `SystemInfoCollector` сохраняет version/build/commit/dirty,
путь, timestamp, SHA-256 и MVID в `system-info.json`; `CrashPackageService.BuildMetadata`
дублирует критичные build-поля в `metadata.json`, поэтому ревизия доступна даже при
частичном отказе collectors.

Для необработанного исключения трансляции используется синхронизированный с UI
путь, гарантирующий создание отчёта до окна ошибки:

```text
TranslationServices.CreateNewTranslator/EditExistingTranslator catch
→ ShowTranslationErrorAsync(ex, editor, normalizedSourceText, operation)
→ CrashReportArtifact.Json("translation-parameters.json", ...)
  + CrashReportArtifact.Text("source-program.txt", editor.Text)
  + optional "translation-input.txt" when normalized input differs
→ IExceptionDiagnosticReporter.ReportAsync
→ CrashPackageService.CreateAsync
→ ExceptionCollector + CrashReportArtifactCollector + остальные collectors
→ Bin/CrashReports/<timestamp>_<exception>.zip
→ LoggerUtility.LogError (повторный auto-report подавлен на exception.Data)
→ MessageBoxCustom.Show
```

`CrashReportArtifact` — общий extension point для контекстных JSON/текстовых
файлов без зависимости `Ask.Diagnostics` от вызывающей подсистемы.
`CrashReportArtifactCollector` проверяет, что имя вложения остаётся внутри
каталога пакета. Параметры трансляции содержат операцию, путь/имя/расширение
исходника, длину и число строк. Исходная программа сохраняется без изменения;
если фактический нормализованный вход транслятора отличается, он добавляется
отдельным файлом. Регистрация и путь задаются в
`MainWindow/Init/PreStartupInitializer.cs`; общий `ICrashPackageService` также
используется глобальными WPF/AppDomain/TaskScheduler handlers.

`CommandHistoryBridgeHostedService` connects static
`DiagnosticCommandHistory.RecordCommand/RecordResponse` calls from transport
protocols to bounded `CommandHistoryService`.

## Equipment Architecture

### Shared device model

`Ask.Core.Shared.Interfaces.DeviceInterfaces.IDevice` is the root contract.
`DeviceWithIP`, `DeviceWithCOM`, `DeviceWithUSB` implement common state and expose
`IConnectable`, `IDeviceProtocol`, `IConnectionInfo`, `ConnectionDetails`.

There are no separate concrete “Idle device” classes. Real and idle are branches
inside application adapters, runtime managers and transports, all controlled by
the global `ExecutionConfig`.

### Programmable power supply contracts

`Ask.Core/Shared/Interfaces/DeviceInterfaces/PowerSupply/IPowerSupply.cs` —
общий контракт внешнего программируемого источника постоянного напряжения/тока, наследует `IAttachableDevice`.
Namespace: `Ask.Core.Shared.Interfaces.DeviceInterfaces.PowerSupply`.
Отдельные contracts в `PowerSupply/Capabilities/` (тот же namespace с `.Capabilities`):

- `IVoltageManager` → `VoltageManager`: настраиваемые `MinVoltage`, `MaxVoltage`, `VoltageStep`,
  `SetVoltageAsync` / `GetVoltageAsync` (вольты).
- `ICurrentManager` → `CurrentManager`: настраиваемые `MinCurrent`, `MaxCurrent`, `CurrentStep`,
  `SetCurrentAsync` / `GetCurrentAsync` (амперы, уставка ограничения тока).
- `IOutputManager` → `OutputManager`: `SetOutputStateAsync` / `GetOutputStateAsync`.
- `IMeasurementManager` → `MeasurementManager`: `MeasureVoltageAsync` / `MeasureCurrentAsync`.

Уставки и измерения представлены `decimal`; все операции принимают `CancellationToken`.
Шаг — программное ограничение уставок относительно минимума, не физическое разрешение выхода.
Чтение уставки отделено от измерения фактического выхода. `IPowerSupply.PintNumber`
задаёт номер ПИНТ 1–4, используемый командой `ВИ`; аппаратный `Number` остаётся
идентификатором устройства внутри тестера. `IPowerSupply.NumberChassis` задаёт логическую принадлежность выбранному тестеру;
источник остаётся внешним устройством, не модулем МиНТ. Также наследует `IDeviceToDtoConverter<PowerSupplyDto>`.
`B5108.Convert()` сохраняет подключение и пользовательские диапазоны/шаги U/I; текущие уставки не сохраняются.
Внешние источники не объединяются с модулем МиНТ и его `IPowerSourceModule`.

Runtime implementation: `Ask.Device.Runtime/Device/B5108.cs` (`Ask.Device.Runtime.Device.B5108`)
наследует `DeviceWithTcpIp`. Конструктор задаёт тип `DeviceType.PowerSupply`, порт 80,
timeout 3000 мс, команды `*IDN?` / `*RST`, ожидаемую модель `B5-108`.
Адрес передаётся конструктору или через `ConnectionDetails`; IP не зашит в production-код.
Значение enum добавлено после `Unknown`, прежняя нумерация сохранена.

Конструктор создаёт отдельные `VoltageManager(this)`, `CurrentManager(this)`,
`OutputManager(this)`, `MeasurementManager(this)` в `Ask.Device.Runtime/Function/B5108/`.
Подключение — существующий `Function/Base/Connected/Transport(this)`.
Общий TCP-транспорт получил ветку `IPowerSupply` в `TcpTransport`:
идентификация через протокол, один канал вместо отдельного диагностического сокета,
закрытие реального протокола при отключении, отправка `*RST` при сбросе.
Другие устройства сохраняют свои существующие ветки подключения.

Прикладная композиция: `Ask.Device.Application/Composition/DeviceApplicationComposer.cs`
→ четыре отдельных adapters из `FunctionAdapters/B5108/`
→ оборачивание соответствующих runtime-менеджеров с сохранением загруженных диапазонов и шагов.
Общая оболочка `EquipmentTrackingConnectable` продолжает регистрировать обращения к подключению.
Для методов capability-интерфейсов после `CancellationToken` предусмотрен необязательный
`IUserInteractionService`, передаваемый прикладным adapters в `UserActionHelper`.
Runtime-менеджеры связывают токен аргумента с токенами `IUserInteractionService`
и `EquipmentExecutionContext` до ожидания общей блокировки и передают его в TCP/Idle-запросы.
Ветка источника в `TcpTransport` также связывает отмену UI и контекста выполнения.

Call chains:

- `ConnectableManager.ConnectAsync/InitializeAsync` → `Transport` → `UserActionHelper`
  → `TcpTransport` → `DeviceProtocolEmulator.CreatePowerSupply` → `*IDN?`
  → `PowerSupplyResponseProcessor.CheckInitialization` → `ConnectionInfo.IsConnected`
  → `EquipmentMessages`.
- `VoltageManagerAdapter.SetVoltageAsync` / `CurrentManagerAdapter.SetCurrentAsync`
  → `UserActionHelper.RunWithUserRepeatAsync` → runtime `VoltageManager` / `CurrentManager`
  → проверка загруженного из конфигурации диапазона и шага
  (defaults Б5-108: 0–150 В / 0–5 А и 0.1 В / 0.001 А)
  → общий per-device `OperationLock` протокола из `CreatePowerSupply`
  → `VOLT:LIM?` / `CURR:LIM?` → проверка текущего LIM
  → `VOLT <value>` / `CURR <value>` без ожидания ответа
  → `SYST:ERR?` → `PowerSupplyResponseProcessor.EnsureNoError`
  → `VOLT?` / `CURR?` → `EnsureSetpoint` → публикация результата adapter.
- `OutputManagerAdapter` → `UserActionHelper` → runtime `OutputManager`
  → общая блокировка → `OUTP ON/OFF` → `SYST:ERR?` → `OUTP?` → проверка readback.
  Getter возвращает `false` для выключенного выхода как успешный результат операции;
  `GetRegulationModeAsync` → `STAT:OPER:COND?` → разбор битов включённого выхода и
  стабилизации тока в `PowerSupplyResponseProcessor`.
- Getters уставок → `VOLT?/CURR?`; `MeasurementManager` → `MEAS:VOLT?/MEAS:CURR?`
  → `PowerSupplyResponseProcessor.ParseNumber` / `ParseOutputState`.
- Общая Real/Idle-подцепочка: `Ask.Device.Emulator/DeviceProtocolEmulator.cs`
  → `CreatePowerSupply` (ConditionalWeakTable по IPowerSupply, общая блокировка транзакций)
  → существующий `ModeSelectingDeviceProtocol` с отменой из `EquipmentExecutionContext`
  → Real: `device.DeviceProtocol` → `TcpProtocol`
  → `EnsureConnectionAsync` → `TcpClient.ConnectAsync`
  → `SendCommandAsync` → ASCII + LF / `NetworkStream.WriteAsync`
  → `NetworkStream.ReadAsync` до LF (фрагментированные ответы, максимум 8192 символа).
  Ограничение длительности Real-операции обеспечивает готовый `ModeSelectingDeviceProtocol`.
  Числа SCPI представлены `decimal` и invariant culture.
- Idle: тот же поток SCPI-команд → `Ask.Device.Emulator/PowerSupply/PowerSupplyEmulatorProtocol.cs`.
  Эмулятор хранит U/I и выход; сетевых обращений нет. Измеренное напряжение равно уставке при
  включённом выходе, иначе 0; ток равен 0 (нагрузка не моделируется).
  `IdleHardwareErrorSimulator` создаёт `DeviceException`; переключение режима не переносит
  Idle-уставки в физический источник.
- `ViCommandExecutor` → `PowerSupplies.GetDeviceByNumberChassisAsync` /
  `SwitchingDevices.GetDevicesByNumberChassisAsync` → при явной паре проверка активной
  стойки и подключённых линий `RelayBusSelection.ValidateSupplyPair`, пересечения
  настроенных пар ПИНТ/УКШ и пары по `BusType` модулей МКР шасси источника
  → инициализация обоих устройств → безопасное `OUTP OFF` → установка/сброс U/I
  → `ConnectorManager.ConnectPINT` или отключение зарегистрированной пары ПИНТ
  → при включении `OUTP ON` и контроль режима
  через `STAT:OPER:COND?`. Устройства входят в `EquipmentService.GetAllDevices()` и
  поэтому сбрасываются общим завершением/`ОС`.
- `Transport.DisconnectAsync` → `TcpTransport` → блокировка общего протокола
  → dispose реального протокола → закрытие сокета → IsConnected=false.
  `ResetAsync` → `*RST` через Real/Idle → закрытие канала → IsConnected=false → `IsReset`.
  Real-сброс перезапускает прибор; его состояние после старта зависит от сохранённых настроек.

Ответы разбирает `Ask.Device.ResponseProcessor/PowerSupply/PowerSupplyResponseProcessor.cs`.
Разбор системной ошибки переиспользует существующий SCPI checker мультиметра.
Диапазон/шаг/LIM → `ArgumentOutOfRangeException`; ошибка SCPI/readback/формата → `DeviceException`;
нет ответа → существующий `DeviceNoResponseException`, пользовательская отмена распространяется.
Adapters публикуют аппаратные ошибки и передают их существующему `UserActionHelper` для Retry/Abort.
`EquipmentMessages.PublishPowerSupplyOperationResultAsync` → `EquipmentMessageBuilder`
→ `EquipmentMessagePublisher`; внешний источник отображается без фиктивного адреса шасси.
Общие сообщения подключения/инициализации/отключения/сброса также поддерживают `IPowerSupply`.
Setters не включают выход, не меняют LIM и не вызывают `*SAV`.

`TcpProtocol` сохраняет исходный двухаргументный конструктор и режим чтения остальных устройств;
третий аргумент включает чтение до LF. `Dispose` закрывает текущий канал, следующий запрос может
открыть новый. При отмене LF-чтения канал закрывается во избежание позднего ответа следующей команде.
В LF-режиме ошибки отправки не скрываются: I/O/socket → `DeviceTransportException` для setters;
ошибки чтения → `DeviceNoResponseException`. Legacy-ветки остальных устройств не изменены.

Проверки: `Ask.Engine.UnitTests/DeviceRuntime/B5108Tests.cs` — раздельные менеджеры/композиция,
валидация, readback/errors, Idle, отмена, сериализация параллельных U/I и loopback TCP.
Отдельно проверена отмена из UI во время уже выполняющегося запроса измерения.

БД: `Ask.Core/Shared/DTO/Devices/PowerSupply/PowerSupplyDto.cs` → отдельная таблица `PowerSupplies`
в `AppDbContext.Device.cs`. Поля AttachableDeviceDto (включая NumberChassis и `SupportedBusPairs`),
`PintNumber` (default 1, допустимо 1–4), TCP `Port` (default 80),
`MinVoltage`/`MaxVoltage`/`VoltageStep` в В (defaults 0/150/0.1) и
`MinCurrent`/`MaxCurrent`/`CurrentStep` в А (defaults 0/5/0.001).
Текущие U/I и включение выхода в БД не сохраняются.
`Ask.DataBase.Provider/Services/Devices/PowerSupplyDtoService.cs` использует существующий `CrudService<T>`.
`Ask.DataBase.Engine/Static/Devices/PowerSupplies.cs` → `DeviceRuntime` → ветки `IPowerSupply` в `DeviceEngine`
→ DTO service → `PowerSupplyMapper` / `DeviceMapperRegistry` → `DeviceBuilder`
→ `DeviceApplicationComposer` → runtime с отдельными прикладными adapters.
Поддержаны Create/CreateRange/GetById/GetAll/GetByNumber/Update/Delete/DeleteAll, а также
GetDevicesByNumberChassis/GetDeviceByNumberChassis. Номер источника уникален внутри выбранного тестера.
Маппер переносит общие поля через ReflectionMapper, номер ПИНТ, порт в ConnectedProfile, проверяет
номер ПИНТ и рабочие пределы и применяет их к runtime-менеджерам до
`DeviceApplicationComposer`; adapters сохраняют эти значения. Форма настройки показывает номер ПИНТ
списком 1–4; общая форма устройств сохраняет допустимые пары шин. МКР выбирает одну пару,
ПИНТ — любое непустое подмножество AB2–AB4, ППУ — AB1, УКШ, мультиметр и МиНТ —
любое непустое подмножество AB1–AB4. Импорт конфигурации отклоняет пары вне аппаратного диапазона,
значения номера ПИНТ вне диапазона и дубли номеров ПИНТ.
При удалении/замене записи DeviceCache освобождает `B5108.Dispose` → TCP-протокол.

Схема: миграции `20261029090000_AddExternalPowerSupplies`, `20261029100000_AddPowerSupplyChassis`,
`20261111090000_AddPowerSupplyOperatingLimits`, `20261116090000_AddPowerSupplyPintNumber`,
`20261117120000_AddSupportedBusPairs` и snapshot,
общий SQL `Ask.DataBase.Provider/Services/Devices/PowerSupplyStorageSql.cs`.
`DatabaseInitializationService.InitializeAsync` после применения/принятия схемы вызывает
`EnsurePowerSupplyStorageAsync`: CREATE TABLE IF NOT EXISTS нужен также для legacy-БД,
миграции которых принимаются как уже применённые. Существующие строки не меняются;
настроенные устройства автоматически не создаются. NumberChassis, PintNumber и шесть колонок рабочих
пределов и `SupportedBusPairs` добавляются также в legacy-таблицы; старые записи без принадлежности сохраняют NumberChassis=0,
номер ПИНТ получает значение 1, тестер за пользователя не выбирается, а пределы получают defaults Б5-108.
В root-редакторе БД таблица видна через reflection DbSet.
Проверки: `Ask.Engine.UnitTests/DataBase/PowerSupplyStorageTests.cs` — миграции новой базы,
идемпотентное добавление таблицы и сохранение старых данных, CRUD и восстановление LAN-конфигурации.

Конфигурация UI (общий список устройств выбранного тестера):
`UI/Controls/Settings/DeviceConfig/DeviceManager/DeviceManagerControl.xaml(.cs)`
содержит отдельный `DeviceListControl` с заголовком
«Программируемый источник напряжения и тока».
`PopulateDevicesAsync` в `DeviceConfigControl.xaml.cs` загружает DTO только по NumberChassis
выбранного тестера; события PowerSupplyEvent/EditPowerSupplyEvent открывают
`UI/Controls/Settings/DeviceConfig/PowerSupply/PowerSupplyWindow.xaml(.cs)` в существующем DrawerHost.

Добавление/редактирование:
`PowerSupplyWindow.SetSettings(headUnit, editingDto)` → общий `DeviceSettingsControl`
→ `LoadDeviceModels<IPowerSupply>` → ReflectionHelper → B5108
→ определение DeviceWithIP → общий блок IP, общая валидация и синхронизация номера с последним октетом.
Разметка дополнительных параметров вынесена в
`Ask.UI/Features/EquipmentConfiguration/PowerSupply/PowerSupplySettingsControl.xaml`:
номер ПИНТ (список 1–4), TCP-порт (default 80, допустимы 1–65535),
минимум/максимум/шаг напряжения в В и тока в мА.
Code-behind этого контрола проверяет значения и преобразует ток в амперы перед записью DTO.
Валидация требует неотрицательный минимум, максимум больше минимума и положительный шаг
не больше диапазона. `UI/.../DeviceSettingsControl.PowerSupply.cs` только создаёт XAML-контрол,
помещает его в `AdditionalSettingsContainer` и подключает поля к общей подсветке ошибок.
`LoadFromDevice` восстанавливает номер ПИНТ, порт, IP и пределы; ток из DTO переводится
из А в мА для отображения.
`SaveEvent` → `DeviceSettingsProcessorBase.ProcessDevice<PowerSupplyDto>`
(общий номер, IP и NumberChassis) → `ApplyPowerSupplySettings` → DeviceBuilder
→ `PowerSupplyMapper.ValidateOperatingLimits` → PowerSupplies.Create/Update
→ RequestSave → RefreshDeviceListAsync по текущему тестеру.
Удаление → `DeviceListControl.RemoveDeviceFromDatabaseAsync` → PowerSupplies.Delete;
удаление тестера также удаляет его источники через DeleteDevicesForChassisAsync.
Права редактирования секции наследуют общий SetEditingEnabled, отдельного root-ограничения
на конфигурацию источника нет.

Экспорт/импорт/печать:
`UI/Controls/Settings/Configuration/DeviceConfigurationFileModel.cs` содержит PowerSupplies;
DeviceConfigurationService экспортирует PintNumber/NumberChassis/IP/Port и рабочие пределы U/I,
проверяет принадлежность тестеру, уникальность номера ПИНТ во всей конфигурации,
дубликаты аппаратных номеров в пределах тестера, TCP-порт и диапазоны/шаги;
импорт включает источники в существующую транзакционную
полную замену конфигурации. Старые JSON без раздела читаются с пустым списком, как остальные секции.
DeviceConfigurationPrintService выводит раздел «Программируемый источник напряжения и тока»
у соответствующего тестера, номер ПИНТ и TCP-порт.

Сервисное управление UI:
root → Администрирование → Сервисные утилиты → «Источники питания».
`AdminServices.GetPowerSuppliesAsync` → PowerSupplies.GetAllAsync
→ `ServiceUtilitiesControl` → `Ask.UI/Features/ServiceTools/PowerSupply/PowerSupplyControl.xaml(.cs)`.
Здесь только выбор уже настроенного источника и ручное управление, без сохранения LAN и создания записей.
Список показывает модель, номер тестера и номер источника; справа остаётся общая консоль SetCommand.
Уставки редактируются через NumericComboBox: U в В, I в мА; минимум, максимум, шаг и подписи
берутся из загруженных `IVoltageManager`/`ICurrentManager`, перед CurrentManager значение переводится в амперы.
Подключение → ConnectableManager.InitializeAsync → чтение уставок/выхода/измерений, без включения выхода.
Отключение связи не является выключением выхода; выключение выхода доступно и при непроставленном IsConnected.
Выход и измерения вызывают отдельные managers; polling отсутствует.
Операции защищены ExecutionRunGuard, текущей ролью Root и отменой при Unloaded/кнопке отмены.
Ошибки выводятся в StatusText и общий журнал, светлая/тёмная темы используют существующие resources.
Root-сервисные функции не добавляются в пользовательскую справку.
Проверки UI: `Ask.UI.UnitTests/Features/ServiceTools/PowerSupplyControlTests.cs`
и `PowerSupplyConfigurationTests.cs`: общий IP-редактор и TCP-порт, секция списка, привязка
к тестеру в JSON, root-сервисное управление и рендер тематических состояний.
Независимый исследовательский прототип остаётся в `TestConsole/B5108/`.

##### Самоконтроль Б5-108

- `Ask.UI/Components/DeviceSelectorPanel/DeviceSelectorPanel.xaml.cs` загружает источники
  через `PowerSupplies.GetAllAsync`, определяет `DeviceType.PowerSupply` и получает пункты
  из `IPowerSupply.SelfTestManager.GetTestTypeEnum`. Доступна проверка напряжения.
- `Ask.Engine/Tests/SelfControl/ModuleSelfExecutor.cs` → `GetFastMeterSafe`
  (первый настроенный мультиметр) + `SwitchingDevices.GetDevicesByNumberChassisAsync`
  (УКШ того же шасси) → `ISelfTestCheckerPowerSupply.StartSelfCheck`
  → `B5108.SelfTestManager` → `Ask.Device.Runtime/Function/B5108/SelftTest/SelfTestManager.cs`.
- `StartSelfCheck` добавляет `DeviceExecutionResult` / `TestExecutionResult`, инициализирует
  источник, мультиметр и УКШ через их `ConnectableManager.InitializeAsync`, затем
  `ConnectorManager.ConnectMultimeter(AB2)` + `ConnectPINT(AB2)`, выбирает DCV,
  отключает выход, выставляет 0 В и ограничение тока 0,10 А, затем включает выход.
  Для точек 0,1–0,9 В и 1–9 В
  `CheckVoltagePointAsync` задаёт напряжение через `VoltageManager` → `VOLT`, затем
  вызывает `IMultimeter.DcVoltageManager.MeasureDCVoltageAsync` → `DCVMeasurementBase`
  → `MeasurementBase` → профиль мультиметра и Real/Idle адаптер. Допуск по уставке
  ±(0,01 В + 1 %), обе границы включены. Брак записывается в `TestExecutionResult.Errors`.
- `Ask.Device.ResponseProcessor/PowerSupply/PowerSupplySelfTestMessages.cs` →
  `EquipmentMessages` / `SelfTestMessages` / `MeasurementMessages` → экранный протокол.
  Ток имеет методы оформления точки, результата, погрешности и брака; измерение тока
  в самоконтроле отсутствует, а `CurrentManager.SetCurrentAsync(0.10m, ...)` задаёт
  защитное ограничение перед включением выхода и после завершения измерений.
- `finally` в менеджере → `EquipmentExecutionContext.EnterMandatoryFinalization`.
  Независимые шаги финализации выключают выход (если он ещё не отключён), сбрасывают
  напряжение в 0 В и ток в 0,10 А, затем отключают мультиметр и ПИНТ от AB2. Ошибка
  одного шага журналируется, но не препятствует следующим; при наличии основной ошибки
  она сохраняется, а при штатном тесте первая ошибка финализации пробрасывается.
  Коммутация ПИНТ проходит через `ConnectorManager.SetPINTState` →
  `DeviceCommand(5, 5, bus, 1|2)` → `DeviceBusCommutationQueryExecutor` → Real/Idle
  protocol → `DeviceBusCommutationResponseProcessor.CheckEquipmentOperationAsync`;
  сервис вывода передаётся до response processor, поэтому подключение/отключение попадает
  в экранный протокол согласно настройкам отображения соединений.
  `Ask.UI/Features/ProtocolNew/Execution/ActionExecutor.cs` исключает `IPowerSupply` из
  общего сброса самоконтроля, чтобы `*RST` не изменял предел тока. Источник остаётся
  в учёте использованных устройств для протокола.

### Device matrix

| Interface | Runtime implementation | Managers/adapters | Protocol/transport | DB facade |
| --- | --- | --- | --- | --- |
| `IChassisManager` | `ManagerChassis` | runtime `PowerManager`; no application adapter | `ChassisQueryExecutor` → Real UDP / stateful Idle emulator | `ChassisManagers` |
| `IPowerSupply` | `B5108` | отдельные Voltage/Current/Output/Measurement managers, общий Transport + application adapters | Real TCP:80 / PowerSupplyEmulatorProtocol | `PowerSupplies` |
| `IRelaySwitchModule` | `ModuleRelayControl` | adapters for Point/Bus/Meter; runtime SelfTest | `ModuleRelayControlQueryExecutor` → Real UDP / stateful Idle emulator | `RelaySwitchModules` |
| `IPowerSourceModule` | `ModuleVoltageCurrentSource` | adapters for Voltage/Current/Bus; runtime SelfTest | `Transport` → UDP | `PowerSourceModules` |
| `ISwitchingDevice` | `DeviceBusCommutation` | adapters for Connector/Relay/Resistor/Capacitor; runtime SelfTest | `DeviceBusCommutationQueryExecutor` → Real UDP / Idle emulator | `SwitchingDevices` |
| `IMultimeter` | `KeysightDevice` | runtime measurement profiles/managers | `DeviceProtocolEmulator.QueryMultimeterAsync` → Real `TcpProtocol:5025` / `MultimeterEmulatorProtocol` | `FastMeters` |
| `IMultimeter` | `MultimeterB7783` | shared runtime measurement managers | `DeviceProtocolEmulator.QueryMultimeterAsync` → Real `UsbProtocol` / `MultimeterEmulatorProtocol` | `FastMeters` |
| `IBreakdownTester` | `GPT79904` | application ACW/DCW/IR/System adapters over runtime managers | `BreakdownTesterCommandProtocol` → Real `ComProtocol` / `BreakdownTesterEmulatorProtocol` | `BreakdownTesters` |
| `IUninterruptiblePowerSupply` | `MikUps1101rRmDevice` | application Connectable/Power adapters | `UsbProtocol` → `UsbCommandHandler`/ViewPower | `UninterruptiblePowerSupplies` |
| `IRack` | отдельной реализации в текущем production-коде нет | data/identity role | не определён | `Racks`; сохранённый `DeviceClass` должен указывать на доступный совместимый тип |

### Real equipment command flow

Representative МКР point command:

```text
executor/strategy
→ IRelaySwitchModule.PointManager.ConnectRelayAsync
→ PointManagerAdapter
→ UserActionHelper.GetRunWithUserRepeatAsync
→ runtime PointManager.ConnectRelayAsync
→ DeviceCommand(8, point, bus, action).ToString
→ ModuleRelayControlQueryExecutor.QueryAsync
→ IDeviceProtocol.QueryAsync
→ UdpProtocol.QueryAsync
→ OperationLock.LockAsync
→ ResolveIpAddress / GetLastOctet
→ GetClient (reuse by endpoint/input port or bind a new UdpClient)
→ DrainPendingResponsesAsync
→ UdpClient.SendAsync
  ├─ SocketError.NoBufferSpaceAvailable: CloseClient → 50 ms → one SendAsync retry
  └─ other failure: CloseClient → DeviceTransportException
→ UdpClient.ReceiveAsync with linked timeout
  ├─ configured device IP: return payload
  ├─ foreign IP: continue within the original timeout
  └─ timeout/cancellation: CloseClient; timeout for MKR/UKSh/chassis throws DeviceNoResponseException,
     cancellation propagates; MINT retains the legacy warning response
→ ModuleRelayControlQueryExecutor.ThrowIfFirmwareRejectedCommand
  ├─ Status absent/success → ModuleRelayControlResponseProcessor validation
  → PointManagerAdapter возвращает результат или создаёт ошибку через RelayExceptionFactory
  └─ Status = UnknownCommand / InvalidParametr / InvalidParameter
    → ModuleRelayControlProtocolException(device, operation, localized error, firmware status)
    → UserActionHelper catches hardware exception
    → IUserInteractionService.ShowMessageAsync(MessageType.Error, skipPause: true)
    → protocol line "МКР chassis.number: operation. Системная ошибка. reason [ERR]"
    → existing Retry / Continue / Abort equipment flow
```

Сброс всех точек МКР использует пакетную команду
`11.1.<PointCount>.32` через `PointManager.DisconnectingAllPoint`;
Idle-эмулятор должен возвращать подтверждение для действий диапазона `31/32`,
иначе `ModuleRelayControlQueryExecutor` получает пустой ответ и считает операцию
неуспешной.

`Ask.Device.ResponseProcessor.ModuleRelayControl.ResponseProcessing.ModuleRelayControlResponseProcessor`
предоставляет новые проверки ответов подключения/отключения одной точки. Методы
`CheckPointConnectionAsync`, `CheckPointDisconnectionAsync`,
`CheckVerifiedPointConnectionAsync` и `CheckVerifiedPointDisconnectionAsync` принимают
сырой JSON, ожидаемый `IRelaySwitchModule`, номер точки, шины и необязательный
`IMessageOutputService`. Публичный API не содержит булевого переключателя режима проверки.
`PointConnectionResponseChecker` проверяет
`ModuleName == "MKR"`, `NumberChassis`, `NumberDevice`, точную строку `Answer`
для команды `8` или `82`, а для команды с аппаратным контролем также `Checked == true`.
`PointSelfTestChecker` десериализует ответ команды `TEST_MKR` (`6.<point>`), проверяет
идентификатор МКР, ожидаемый `NumberPoint`, прошивочный статус `sucsess` и обязательную
истинность `ConnectPoint`, `DisconnectBusA`, `DisconnectBusB` и `SelfControl`; пустой,
повреждённый или частично неуспешный ответ даёт `false`. Runtime
`SelfTestManager.CheckPoint` после `IRelaySwitchModule.PointManager.CheckPoint` передаёт сырой
ответ в `ModuleRelayControlResponseProcessor.CheckPointSelfTestAsync`. Processor сохраняет
прежние строки `SelfTestMessages` (`Точка N`, детализацию подключения и отключения от шин),
добавляет `ModuleRelayControlError.PointError` в итоговые ошибки и обрабатывает повреждённый
ответ строкой `Ошибка данных!`; прежняя runtime-модель `SelfPointModel` удалена.
`ISelfTestCheckerModuleRelayControl.CheckPointAsync` предоставляет отдельный одиночный путь
самоконтроля точки для сервисного UI:
`RelaySwitchModuleControl.CheckPointButton_Click`
→ `SelfTestManager.CheckPointAsync`
→ `IConnectable.InitializeAsync`
→ `IPointManager.DisconnectingAllPoint`
→ `IMeterManager.ConnectMeterAsync`
→ `IPointManager.CheckPoint` (`6.<point>`)
→ `ModuleRelayControlResponseProcessor.CheckPointSelfTestAsync`
→ `IMeterManager.DisconnectMeterAsync`
→ повторный `IPointManager.DisconnectingAllPoint` в `finally`.
Метод проверяет диапазон `1..PointCount`, поддерживает отмену между аппаратными операциями
и использует тот же Real/Idle-маршрут, что и полный самоконтроль точек.
Полный и одиночный самоконтроль точек всегда отправляют физическую команду подключения
внутреннего измерительного тракта МКР перед проверкой. Завершение, отмена и ошибка проходят
через `finally`, который отключает измеритель и затем освобождает все точки. Адаптер не
пропускает повторный `ConnectMeterAsync` по локальному флагу, поскольку аппаратное состояние
может измениться после прерванного запуска независимо от состояния runtime-кэша.
Idle `ModuleRelayControlEmulatorProtocol` для команды `6.<point>` учитывает настройку
ошибки измерения: любой `ErroneousMeasurementType`, кроме `None`, детерминированно делает ложным один из этапов
`ConnectPoint`/`DisconnectBusA`/`DisconnectBusB` (по номеру точки) и возвращает
`SelfControl = false`. Персональная аппаратная симуляция устройства не подменяет
результаты измерительных команд `6` и `10`, но всегда возвращает пустой ответ для
неизмерительных команд выбранного МКР.
`ExternalBusSelfTestChecker` обрабатывает ответ команды `AUTOTEST_EXTERNAL_BUS`
(`10.<bus>`): проверяет идентификатор МКР, ожидаемый `NumberBus`, соответствие четырёх номеров
реле таблице прошивки, `ConnectProtect`, `ConnectMain` и `Error == 0`. Runtime
`SelfTestManager.CheckBus` передаёт сырой ответ в
`ModuleRelayControlResponseProcessor.CheckExternalBusSelfTestAsync`; processor сохраняет
прежние строки `Шины ABN`, `Подключение защитных реле(...)` и
`Подключение основных реле(...)`, а повреждённый ответ, чужой адрес или другую шину выводит
как `Ошибка данных!`. Прежняя runtime-модель `SelfBusModel` удалена. В Idle команда `10.<bus>`
при симуляции ошибки измерения случайно выбирает один из трёх равновероятных исходов: оба этапа
исправны, отказ защитных реле или отказ основных реле. При отказе возвращается ненулевой `Error`;
аппаратная симуляция выбранного МКР не перехватывает эту измерительную команду.
После проверки processor напрямую вызывает
`EquipmentMessages.PublishPointOperationResultAsync`. `EquipmentMessageBuilder` формирует
device-строку вида `Модуль МКР-350(1.6) - Подключение точки 1 к шине [A] : [ОК]`;
решение об отображении принимает `Ask.Protocol.Messages` через общий `ShouldPublish`.
`PointManagerAdapter` для четырёх одиночных операций не выполняет повторную проверку
`DeviceDisplayConfig` и не публикует дублирующее сообщение; он передаёт
`IUserInteractionService` в runtime `PointManager` и сохраняет только user retry/error boundary.
Все используемые production-команды МКР теперь проходят через
`ModuleRelayControlResponseProcessor`: `1` (инициализация), `2` (сброс), `4` (шины),
`5`/`7` (измеритель), `6` (самоконтроль точки), `8`/`82` (одиночная точка),
`10` (самоконтроль внешней шины), `11` (диапазон точек) и `81` (переподключение точки).
`CommandResponseChecker` проверяет идентификатор МКР и точное значение `Answer`;
`CommandStatusChecker` преобразует `UnknownCommand`/`InvalidParametr` в
`ModuleRelayControlProtocolException`. Runtime-менеджеры больше не используют
`BaseResponse.FromJson` для ответов МКР. Публикация результатов этих операций, включая
инициализацию, сброс и агрегированное отключение сохранённых точек, вызывается через processor;
заголовки и информационные строки самоконтроля МКР также маршрутизируются через processor.
Для команды измерителя `7` processor различает оба штатных ответа: `7.1` означает наличие
замыкания, `7.2` — его отсутствие; повреждённый ответ или чужой адрес остаётся аппаратной
ошибкой. `MeterManagerAdapter` считает оба состояния успешно полученным измерением и запускает
интерактивный повтор только при исключении. `CrossConnectionTests` повторно включает измеритель
проверяющего МКР перед каждой точечной частью, поскольку сброс после предыдущей части выключает его.
В `Ask.Device.Runtime/Function/ModuleRelayControl/` и соответствующих application adapters
не осталось прямого разбора JSON или прямых вызовов `DeviceMessages`, `EquipmentMessages` и
`SelfTestMessages`; решение о видимости остаётся внутри `Ask.Protocol.Messages`.
Runtime-менеджеры МКР передают исходные ответы и параметры операции в
`ModuleRelayControlResponseProcessor`; модели и проверки протокола находятся в
`Ask.Device.ResponseProcessor/ModuleRelayControl/`.

Representative Keysight measurement:

```text
executor/metrology
→ IMultimeter.ResistanceManager.MeasureResistanceAsync
→ ResistanceMeasurementBase
→ MeasurementBase.MeasureAsync → MeasureOtherAsync
→ SetModeBase / RangeBase → DeviceProtocolEmulator.QueryMultimeterAsync
→ AdapterMeasurementExecutor
→ MeasurementBase.MeasureCoreAsync
→ Simulated.GetSimulatedValue
  → IdleMeasurementErrorSimulator applies None/Rnd/Low/High
  → builds idleResponse
→ DeviceProtocolEmulator.QueryMultimeterAsync(profile.Measure, idleResponse)
  → Real: TcpProtocol/UsbProtocol.QueryAsync → transport
  → Idle: SCPI-compatible scientific-notation response from MeasurementRange
→ MultimeterResponseProcessor.TryParseMeasurement
  → MeasurementResponseChecker → MeasurementResponse
→ rounding
→ range verdict and DeviceMessages.PublishOperationResultAsync
```

Единая обработка ответов Keysight 34465A и В7-78/3 находится в
`Ask.Device.ResponseProcessor/Multimeter/`:

- `MultimeterResponseProcessor.CheckInitialization` проверяет идентификационный ответ;
- `CheckMode` через `ModeResponseChecker` проверяет ответы `FUNCTION?`/профильного `GetMode`;
- `TryParseMeasurement` через `MeasurementResponseChecker` разбирает знак, точку/запятую,
  экспоненту и допустимый текстовый суффикс; SCPI-маркер `9.9E+37` и текстовые ответы
  `OL`/`OVL`/`OVLD`/`OVLOAD`/`OVERLOAD` возвращаются как `MeasurementState.Overload`
  с единым совместимым значением `double.PositiveInfinity`; проверки диапазонов считают
  неожиданную перегрузку браком даже при отсутствующей верхней границе, а UI/протоколы
  форматируют состояние строго строкой `Overload`;
- `TryCheckContinuity` интерпретирует измерение и SCPI-значение перегрузки `9.9E+37`;
- `CheckNoInstrumentError` через `InstrumentErrorResponseChecker` разбирает код и текст
  ответа `SYSTEM:ERROR?`.

Единая обработка ответов GPT-79904 находится в
`Ask.Device.ResponseProcessor/BreakdownTester/`:

- `BreakdownTesterResponseProcessor.CheckInitialization` проверяет идентификационный ответ GPT;
- `CheckMode` проверяет ответы выбора ACW/DCW/IR;
- `TryParseNumber` через `NumericResponseChecker` разбирает знаковые значения, десятичную
  точку/запятую, экспоненту и суффиксы `kV`, `mA`, `Hz`, `GOhm`/`MOhm`;
- `TryParseState` обрабатывает `ON`/`OFF` для режима земли и системных настроек;
- `TryParseMeasurement` через `MeasurementResponseChecker` извлекает последний измерительный
  результат, единицу и статус `PASS`/`FAIL`/`TEST` из составного ответа GPT и возвращает общий
  `Ask.Core.Shared.DTO.Devices.Breakdown.BreakdownMeasurementResponse` для ACW/DCW/IR;
  статус типизирован enum `BreakdownMeasurementStatus` (`Test`, `Fail`, `Pass`), а ответ без
  одного из этих статусов не считается корректным результатом измерения;
- `MeasureHelper.MeasureFullTimeAsync` передаёт разобранный статус в
  `Function/GPT/Managment/MeasureManagment.MeasureAsync`; при округлении значения manager
  сохраняет исходный `Status`. Для ACW/DCW аппаратный `Fail` доходит через application adapter
  до `PiCommandExecutor` и даёт `ПРОБОЙ` даже при токе в допустимом диапазоне.
  Idle-ветка `MeasureHelper.MeasureAsync` возвращает симулированное значение со статусом `Pass`;
- `BreakdownTesterMessages` является фасадом над `Ask.Protocol.Messages` для рабочих операций
  ACW/DCW/IR/System и самоконтроля; существующие тексты сообщений остаются в вызывающем коде.

<a id="breakdown-voltage-ranges"></a>
### Диапазоны установки напряжения GPT

- Предварительная проверка до оборудования: `UIValidationHelper.EnsureValidMetrologyInputAsync`
  → разбор точек/параметров и проверка конфигурации
  → `BreakdownTesters.GetDevicesByNumberChassisAsync(firstPoint.DeviceNumber)`
  → `BreakdownInputValidator.ValidateMeasurement` → `ValidateVoltage` → `VoltageRange.IsAllowed`.
  Общий путь используется метрологией, узловыми и групповыми тестами SI/PI ACW/DCW.
  Для метрологии PI проверяется `DataModel.Param`, для SI и тестов PI — `DataModel.Voltage`;
  ошибка публикуется до `ConnectToEquipment`, reset, коммутации и настройки ППУ.
  Все девять метрологических `Mode*.ExecuteMeasurementProcess` также вызывают
  `MeasurementToleranceCalculator.TryCalculateAsync(mode, data.Param, output)` до
  `ConnectToEquipment`: значение вне таблицы метрологических погрешностей останавливает
  запуск до подключения. Проверки в `PerformMeasurement` сохраняются для повторных измерений.
- `CommandExecutionManager.ExecuteAllCoreAsync` сначала вызывает `ValidateInputsAsync`:
  проверяет ошибки перевода всех команд, определяет шасси по каждой РМ и проверяет
  все PI/SI через `BreakdownInputValidator.ValidateCommand`, включая вложенную `PiCommandModel.SiCommand`.
  Выбор ППУ соответствует порядку шасси РМ и первому найденному устройству, как в
  `EquipmentService.GetBreakdownTesterOrThrow`. Читается runtime-конфигурация без подключения;
  диапазоны повторно проверяются при запуске даже после успешного перевода программы.
  `InputValidationException` выводится через `ValidationMessages.PublishDataErrorAsync`;
  проверка стоит вне цикла исполнения, поэтому ошибка не запускает аварийную КСЦ.
  Файл валидатора: `Ask.Engine/ControlCommandExecutor/Execution/BreakdownInputValidator.cs`.
- `AcwMode`, `DcwMode`, `IrMode` задают диапазоны (В): ACW 50–700 / шаг 2; DCW 50–1000 / шаг 2;
  IR 50–1000 / шаг 50 / исключение 125. Максимумы остаются ограничениями системы.
- `IBreakdownMode<TConfig>.VoltageRange` наследуется интерфейсами `IAcwModeBreakdown`,
  `IDcwModeBreakdown`, `IIrModeBreakdown`; доступ через `IBreakdownTester.{Acw,Dcw,Ir}Manger.VoltageRange`.
  Runtime-режим владеет диапазоном отдельно от `Config`; reset и смена режима не меняют диапазон.
  `DeviceApplicationComposer.Compose` → `{Acw,Dcw,Ir}ModeAdapter` сохраняет диапазон прежнего
  режима и делегирует свойство внутреннему runtime-режиму. `BreakdownTesterMapper` и
  `GPT79904.Convert` явно копируют диапазоны между режимами и прежними полями DTO;
  схема БД и формат JSON конфигурации сохраняются.
- `IBreakdownTester.{Acw,Dcw,Ir}Manger.VoltageRange` → `VoltageManagment.SetVoltageAsync`
  → `VoltageRange.IsAllowed` **до** `CongifHelper.SetParameterAsync` и cached-value shortcut
  → `VoltageHelper.SetVoltageAsync` → SCPI `MANU:{ACW,DCW,IR}:VOLT` (значение в кВ)
  → Real/Idle protocol. Проверка одинакова для Real и Idle.
- `PiVoltageProcessor.Process` выбирает диапазон ACW/DCW из `ParameterContext.Breakdown`,
  `SiVoltageProcessor.Process` — IR; проверяются границы, шаг и исключения до исполнения.
- Сервисные `Modes/{Acw,Dcw,Ir}Mode.xaml.cs.LoadConfigurationAsync` устанавливают
  `NumericComboBox.Minimum/Maximum/Increment/Exceptions` из выбранного устройства.
  Общий `NumericComboBox` сохраняет введённое исключение без округления и добавляет его
  в список выбора; остальные числовые поля продолжают использовать прежнюю сетку.
- `AppDbContext.Device.OnModelCreating` сохраняет три диапазона как JSON в TEXT-колонках
  `BreakdownTesters.AcwVoltageRange/DcwVoltageRange/IrVoltageRange`. `ValueComparer`
  отслеживает изменение полей и списка исключений; `BreakdownTesterMapper` и `GPT79904.Convert`
  копируют диапазоны без разделения изменяемых ссылок между DTO и runtime.
- Миграция `20261006045223_AddBreakdownVoltageRanges` переносит прежние максимумы ACW/DCW,
  минимум `IRMinVoltage` и максимум `SiMaxVoltage`, добавляет шаги/исключение, затем удаляет
  старые колонки. Нулевые/отрицательные legacy-границы заменяются defaults GPT (50 В,
  максимумы 700/1000/1000 В): прежняя автоконфигурация сохраняла IR-границы как нули. `Down` восстанавливает старые границы из JSON; шаг/исключения старой схемой
  не поддерживаются. `DatabaseInitializationService.EnsureBreakdownTesterVoltageColumnsAsync`
  выполняет идемпотентный перенос для схем без истории миграций, включая legacy `PiMaxVoltage`.
- `UI/.../Configuration/DeviceConfigurationService` экспортирует формат версии 2;
  `ParseConfigurationFile` принимает старые scalar поля версии 1 и преобразует их в диапазоны.
  `BreakDownWindow` сохраняет полные диапазоны и не заменяет их defaults при редактировании подключения.
- Проверки: `BreakdownVoltageRangeTests`, `BreakdownVoltageTranslationTests`,
  `BreakdownVoltageRangeStorageTests`, `BreakdownVoltageUiTests` в соответствующих unit-test проектах.

Runtime-путь GPT:

```text
IBreakdownTester / GPT79904
→ application AcwModeAdapter / DcwModeAdapter / IrModeAdapter / SystemSettingsAdapter
→ runtime manager/helper в Ask.Device.Runtime/Function/GPT
→ BreakdownTesterCommandProtocol.QueryAsync
→ Real ComProtocol / Idle BreakdownTesterEmulatorProtocol
→ BreakdownTesterResponseProcessor (режим/число/состояние/измерение)
→ BreakdownTesterMessages → Ask.Protocol.Messages
```

Подключение, отключение, инициализация и сброс `IBreakdownTester` маршрутизируются в
`Transport` через `BreakdownTesterResponseProcessor`; COM-идентификация дополнительно проверяется
в `ComTransport.IsExpectedInitializeAnswer` по `ConnectedProfile.CheckMode`.

Общий `MeasurementBase`, `SetModeBase`, `RangeBase`, `ContinuityMeasurementBase` и
отдельный legacy-путь `B7783/VoltageMeasurementBase` не разбирают ответы самостоятельно.
Публикация рабочих сообщений и результатов самоконтроля мультиметра централизована в
`MultimeterMessages`; тексты и параметры сообщений сохранены в `Ask.Protocol.Messages`.
Заголовки этапов и результаты измерений самоконтроля мультиметра публикуются с
`isBlockStart: false`. При этом `SelfTestMessageBuilder.BuildCommand()` формирует заголовок как
`MessageType.Info`, а не `Command`: `ProtocolUI.CheckBlockStart()` не открывает логический блок,
а `ProtocolListBoxUI.AppendVisibleMessage()` не создаёт сворачиваемую `ProtocolCommandGroup`. Цвет заголовка
и явная step-mode checkpoint сохраняются. Другие потоки самоконтроля сохраняют свою политику блоков.
Сообщения подключения, отключения, инициализации и сброса для `IMultimeter` проходят через
`MultimeterResponseProcessor`. Retry и проверка измерения по допустимому диапазону остаются
в Runtime/Engine.

Для `MultimeterTypeMode.Continuity` общий `MeasurementBase` не вызывает
`RangeBase`: режим прозвонки задаётся профильной командой `CONF:CONT`, а
измерительный запрос выполняется через `MEAS:CONT?` без установки диапазона.

Сопротивление, напряжение, диод и прозвонка сначала выполняют один замер. Если его
результат вне `MeasurementRange`, он отбрасывается и `MeasureOtherAsync` выполняет второй
замер, результат которого становится итоговым независимо от диапазона. Это не усреднение.
`MultimeterB7783` создаёт те же общие managers, что `KeysightDevice`, и использует этот pipeline
с USB-профилями и `READ?`. Абстрактный legacy-класс `B7783/VoltageMeasurementBase` содержит
собственный алгоритм, но наследников и runtime-использований в текущем production-коде нет.
`AdapterMeasurementExecutor` сохраняет повтор обработки неуспешного значения/исключений,
но при `retryOnNoResponse: false` терминальный `DeviceNoResponseException` сразу пробрасывает: повтор обмена уже выполнен
в `MultimeterMeasurementQuery`, поэтому вложенный повтор всего recovery pipeline запрещён.
Серия измерений с усреднением реализована только для ёмкости в
`MeasurementBase.MeasureCapacitanceAsync`; количество задаётся параметром
`ICapacitanceMeasurement.MeasureCapacitanceAsync.measurementCount`.

Получение результата во всех шести режимах и в bool-прозвонке:

```text
MeasurementBase.MeasureCoreAsync / ContinuityMeasurementBase.CheckContinuityCoreAsync
→ MultimeterMeasurementQuery.QueryAsync
  → DeviceProtocolEmulator.QueryMultimeterAsync(measurement command, timeout: profile.Timeout, responseDelay: responseDelay)
    → Real TCP/USB / Idle emulator
  → Real, при DeviceNoResponseException или пустом ответе: максимум два запроса значения без дополнительных пауз
  → если оба не получили ответ: один скрытый запрос ConnectedProfile.Initialize, timeout: 1000
    → без ConnectableManager.InitializeAsync, повторов, звуковой настройки и строки инициализации
    → ответ есть: ещё два запроса измерения без дополнительных пауз
    → ответа нет: существующий путь ошибки измерения
  → ответ → MultimeterResponseProcessor.TryParseMeasurement / TryCheckContinuity
```

Профиль идентификации выбирается по `DeviceWithIP/DeviceWithUSB/DeviceWithCOM`.
Скрытый обмен остаётся в диагностическом журнале команд. Отдельная инициализация через
`MultimeterInitialization` не изменяется. Числа вне допуска, перегрузка и усреднение не
запускают скрытый запрос: они обрабатываются после получения ответа существующей логикой.
Результат recovery запроса содержит `Response/Attempt/MaxAttempts`: до восстановления
номер `N/2`, после восстановления `3/4` или `4/4`. Для повторного успешного обмена runtime
публикует строку результата с суффиксом перед статусом; финальный сбой сохраняет
номер в `DeviceNoResponseException.Operation` для `UserActionHelper`.
Отмена UI, явного запроса и `EquipmentExecutionContext` проходит в транспорт измерения и скрытой идентификации.
Idle выполняет один эмулируемый запрос без скрытой идентификации.
Файл: `Ask.Device.Runtime/Function/Base/Multimeter/Measurements/Common/MultimeterMeasurementQuery.cs`.
Регрессии: `Ask.Engine.UnitTests/DeviceRuntime/MultimeterMeasurementRecoveryTests.cs`.

Инициализация обоих мультиметров использует тот же журнал команд:

```text
IMultimeter.ConnectableManager.InitializeAsync()
→ TcpTransport.InitializeAsync() / UsbTransport.InitializeAsync()
→ MultimeterInitialization.InitializeAsync()
→ DeviceProtocolEmulator.QueryMultimeterAsync(ConnectedProfile.Initialize, idleIdentificationResponse)
  → Real: TcpProtocol / UsbProtocol
  → Idle: идентификационный SCPI-ответ
→ MultimeterResponseProcessor.CheckInitialization
→ Transport.InitialDeviceSoundConfigurator.ApplyOnceAsync
  → KeysightDevice / MultimeterB7783: `SYST:BEEP:STAT OFF`
  → DeviceProtocolEmulator.QueryMultimeterAsync
    → Real: TcpProtocol / UsbProtocol
    → Idle: команда поглощается эмулятором без обращения к физическому прибору
```

`Ask.Device.Runtime/Function/Base/Connected/MultimeterInitialization.cs` выполняет только
идентификационный запрос мультиметра: Real — до трёх попыток с timeout 1000 мс каждая,
перед попыткой 2 пауза 1000 мс, перед попыткой 3 — 2000 мс. Непустой ответ прекращает
повторы; пустой ответ или `DeviceNoResponseException` допускают следующую попытку.
Последнее исключение пробрасывается с сохранением stack trace в существующий
`Transport.ExecuteOperationAsync` → `UserActionHelper`; три пустых ответа возвращают
`Connect=false`. Попытки и паузы логируются, команды/ответы — через существующий
`DeviceProtocolEmulator`. Отмена UI и `EquipmentExecutionContext` передаётся запросам
и паузам. Idle выполняет единственный запрос эмулятору. Предварительное подключение
остаётся в TCP/USB transport; измерения, сброс и другие устройства этот механизм не используют.
Регрессии: `Ask.Engine.UnitTests/DeviceRuntime/MultimeterInitializationTests.cs`.
Внутренний параметр `delayAsync` позволяет тестам проверять точные запрошенные паузы
и их порядок без зависимости от системного таймера; production-вызовы используют `Task.Delay`.

Номер фактически выполненной попытки передаётся callback `onAttempt` из
`MultimeterInitialization` через внутренние overloads TCP/USB в локальную переменную
`Transport.InitializeAsync`. Итог публикуется через
`MultimeterResponseProcessor.PublishInitializationResultAsync(attempt)` →
`EquipmentMessages.PublishInitializationResultAsync(attempt)`: начиная со второй попытки
к `ShowMessageModel.Message` добавляется ` (Попытка N/3)` перед статусом результата.
Первая попытка сохраняет прежний текст. При финальном `DeviceNoResponseException`
суффикс добавляется к `Operation`, поэтому существующий `UserActionHelper` выводит
номер вместе со статусом `[СБОЙ ОБМЕНА]`, сохраняя классификацию ошибки.

После первого успешного идентификационного обмена `Transport` вызывает
`InitialDeviceSoundConfigurator` для конкретного runtime-экземпляра устройства. Для `GPT79904`
тот же шаг выполняется из `Transport.ConnectAsync` и `Transport.InitializeAsync`, после чего через
`BreakdownTesterCommandProtocol` однократно отправляются `SYST:BUZZ:PSOUND OFF` и
`SYST:BUZZ:FSOUND OFF`. Профили `KeysightDevice` и `MultimeterB7783` задают
`SYST:BEEP:STAT OFF`; остальные устройства наследуют пустой список
`ConnectedBaseProfile.InitialBeeperDisableCommands`, поэтому дополнительных запросов не получают.
`InitialDeviceSoundConfigurator` защищён `SemaphoreSlim` от параллельной первичной инициализации и
фиксирует одну попытку на время жизни экземпляра, не сбрасывая её при измерении, reset или reconnect.
Ошибка неподдерживаемой команды записывается как warning и не превращает успешную инициализацию в
ошибку, а повторно команда не отправляется.

`DeviceProtocolEmulator.QueryMultimeterAsync` записывает каждую операцию двумя строками единого формата:
`Команда мультиметра: "..."` и `Ответ мультиметра на "...": "..."`.
Для SCPI-команд мультиметра без `?` этот шлюз передаёт в транспорт `timeout = 0`
и не ждёт ответа; команды с `?` сохраняют заданный `timeout` и `responseDelay`.

`HardwareWatchdogProtocol` оборачивает реальные COM/TCP/UDP/USB-протоколы при их создании
в `DeviceWithCOM`, `DeviceWithIP`, `KeysightDevice`, `MultimeterB7783` и
`MikUps1101rRmDevice`. Он запускает вызов `IDeviceProtocol.QueryAsync` вне вызывающего потока,
ожидает не более 5 секунд и отменяет связанный `CancellationToken`. Если watchdog знает
устройство, превышение границы всегда преобразуется в `DeviceNoResponseException`, в том
числе для вызовов с protocol timeout `0`: этот timeout означает отсутствие внутреннего
ожидания ответа, но не разрешает зависание самой операции. Без устройства сохраняется
`TimeoutException`. Незавершённая нижележащая задача получает наблюдающий continuation,
чтобы её позднее исключение не стало `TaskScheduler.UnobservedTaskException`.
Поэтому защищены как вызовы через `DeviceProtocolEmulator`, так и прямые
обращения к `device.DeviceProtocol`. `ModeSelectingDeviceProtocol` сохраняет вторую watchdog-
границу для реальных обращений через Real/Idle-шлюз; холостой режим ей не ограничивается.
Watchdog ограничивает ожидание вызывающего кода, но не может принудительно завершить уже
зависший нативный вызов VISA внутри процесса.

`UsbCommandHandler` использует ограниченный таймаутом синхронный VISA write/read. Для каждой
команды открывается новый сеанс, перед обменом выполняется VISA `Clear`, а после завершения
сеанс освобождается без автоматической повторной отправки SCPI-команды. Внешняя граница
watchdog В7-78/3 составляет 7 секунд, поэтому внутренний пятсекундный VISA timeout успевает
завершить I/O и освободить блокировку протокола. Зависший за пределами своего timeout нативный
вызов VISA по-прежнему нельзя гарантированно остановить внутри процесса.

Для команды `НЭ` токен `IUserInteractionService.GetCancellationToken()` проходит через
`NeCommandExecutor → IDiodeMeasurement → DiodeMeasurementBase → MeasurementBase →
DeviceProtocolEmulator`. Ошибка установки режима публикуется в UI как ошибка выполнения и
завершает только текущую команду. Ошибка или отсутствие ответа при измерении преобразуется
в отрицательный результат точки, поэтому `CommandExecutionManager` может перейти к следующей
команде программы контроля.

При наличии `IUserInteractionService` низкоуровневая измерительная попытка
выполняется один раз. Ошибка обмена поднимается как аппаратная ошибка до
`UserActionHelper`, который повторяет тот же measurement delegate. Без UI-сервиса
сохраняется прежний внутренний fallback с двумя попытками.

Representative GPT command:

```text
executor
→ IBreakdownTester.{Acw,Dcw,Ir}Manger capability
→ application mode adapter
→ UserActionHelper / AdapterMeasurementExecutor
→ runtime GPT mode/management/helper
→ SCPI-like command string
→ ComProtocol.QueryAsync
→ SerialPortExtensions.UsePort
→ SerialPort.Write/ReadExisting
→ adapter maps failure to typed exception/user action
```

### Adapters and error boundary

`DeviceApplicationComposer.Compose` replaces raw managers for GPT, MINT, МКР,
commutation device and UPS with `Ask.Device.Application.FunctionAdapters`.
Adapters add user retry (`UserActionHelper`), device messages, typed exception
factories and typed result handling. `Transport`, source/current adapters and
active measurement paths также входят в общий интерактивный контур. Аппаратный
`false`/exception передаётся с `deviceTask: true`; корректный измерительный ответ
проверяется на норму внешним Engine-слоем и не смешивается с ошибкой оборудования.
Отклонение команды прошивкой МКР — отдельная типизированная ветка: она всегда публикует
ошибку в экранный протокол до интерактивного выбора оператора.

### Real / Idle

Mode source:

```text
SettingsExecutionDto.IdleModeExecution (SQLite)
→ DatabaseInitializer
→ ExecutionConfig.SetExecutionModel/SetIdleMode
→ ExecutionConfig.IdleModeChange
→ StateEventsBinder updates UI/system state
```

Selection is distributed, not DI-based:

- `ProtocolUI.StartAsync` skips physical power validation in Idle, but blocks non-self-test
  launches when a configured АСКМ has hardware failure simulation enabled;
  `ActionExecutor.StartAsync` skips system reset in Idle;
- chassis and МКР initialization/reset and runtime commands use
  `DeviceProtocolEmulator`, which selects the real UDP protocol or the matching
  stateful emulator;
  - УКШ runtime-команды `4`, `5`, `6`, `7`, `8`, `9`, `41` проходят через
    `DeviceBusCommutationQueryExecutor` и `DeviceBusCommutationEmulatorProtocol`, формируя журналируемый ответ
    в формате прошивки: JSON для `4/5/7/9`, строковое значение для `6/8/41`;
    затем `DeviceBusCommutationResponseProcessor` выбирает специализированную проверку команды
    (`EquipmentCommandResponseChecker`, `BusCommandResponseChecker`, `RelayCommandResponseChecker`,
    `ChainCommandResponseChecker` или `SelfTestCommandResponseChecker`), проверяет `ModuleName`, адрес УКШ
    и точное поле `Answer` либо ожидаемое числовое значение. Менеджеры `ConnectorManager`, `RelayManager`,
    `ResistorManager`, `CapacitorManager` и UKSH SelfCheck не формируют ожидаемые ответы и не разбирают их
    самостоятельно; сообщения операций и самоконтроля проходят через
    `DeviceBusCommutationResponseProcessor`/`DeviceBusCommutationMessages`.
    Все JSON-значения `Answer` заканчиваются точкой: `2.0.1.`, полные ответы команд `4/5/9`
    и сокращённый ответ команды `7` в формате `7.<action>.` согласно `makeAnswer(..., 2)`;
    `JsonCommandResponseChecker` перед строгим ordinal-сравнением удаляет конечные точки из фактического и
    ожидаемого `Answer`, поэтому принимает оба варианта прошивки, но не произвольное вхождение строки;
    команда `6` возвращает `0` при успехе и код несуществующей цепи при ошибке. Idle-эмулятор использует
    те же форматы и при симуляции ошибок измерения случайно возвращает как успешный, так и ошибочный код;
  - остальные UDP/TCP/COM/USB connectable managers возвращают simulated success или обходят I/O;
- relay/source/switch managers update in-memory state and return success;
- `Simulated.GetSimulatedValue` supplies values to the Idle multimeter SCPI-response path;
- GPT helpers/managers skip commands or return configured/simulated values;
- specific Engine strategies may suppress physical validation.

Idle error simulation has two independent persisted settings:

```text
ExecutionControl enum selector
→ SettingsExecutionDto.ErroneousMeasurementType (None/Rnd/Low/High)
→ ExecutionConfig
→ IdleMeasurementErrorSimulator
→ Simulated / MeasurementResultEvaluator / measurement-specific Idle branches
→ None: normal Idle value
→ Rnd: value below or above the allowed range, side selected randomly
→ Low: value strictly below the lower bound
→ High: value strictly above the effective upper bound

ExecutionControl
→ Border "Симуляция ошибок оборудования"
→ одна SettingsCard для каждой строки оборудования
→ DeviceDto.IsHardwareFailureSimulationEnabled
→ отдельная колонка строки устройства в SQLite
→ DeviceBuilder / ReflectionMapper
→ IDevice.IsHardwareFailureSimulationEnabled
→ IdleHardwareErrorSimulator.ShouldSimulateHardwareError(IDevice)
→ requires Idle + the passed device flag
→ deterministic failure (100%)
→ non-measurement Idle manager/transport contract
→ existing adapter/UserActionHelper equipment-error flow
```

Симуляция сбоя `ManagerChassis` («Тестер АСКМ») блокирует запуск проверок в
`ProtocolUI.StartAsync` до создания сеанса и обращения к оборудованию. В Idle для любого
типа проверки, кроме `CheckType.SelfTest`, загружаются настроенные тестеры через
`ChassisManagers.GetAllAsync`; включённый флаг хотя бы одного тестера даёт штатное
сообщение «Не удалось выполнить включение питания системы» и возвращает кнопку запуска.
Флаги перечитываются при каждом запуске, поэтому отключение симуляции позволяет повторить
запуск. Настройки обхода проверки физического питания не отменяют явно выбранную симуляцию.
В Real и самоконтроле эта ветка не загружает тестеры и не влияет на выполнение.
МКР больше не наследуют сбой тестера: `ModuleRelayControlQueryExecutor` всегда передаёт
команды своему Real/Idle-протоколу; собственные флаги ошибок МКР продолжают действовать.
Исключение для самоконтроля определяется типом проверки только при запуске. Кнопка подключения системы
сохраняет прежнее поведение.

The nested `Выполнение с ошибками` settings group is visible only while Idle is
enabled. The measurement selector defaults to `None`; persisted legacy boolean
values remain compatible because `false/0 → None` and `true/1 → Rnd`.
Hardware simulation is disabled for every device by default. `ExecutionControl`
loads all eight device tables and renders one nested `SettingsCard` per concrete
equipment row; save updates only `IsHardwareFailureSimulationEnabled` in SQLite
and synchronizes the same flag on the current cached runtime `IDevice` instance,
so subsequent commands observe the change without restarting the application;
the full runtime device cache is not cleared. Successful device Create/Update/Delete operations in
`DeviceEngine` and a committed bulk import publish
`SystemStateEvents.DeviceConfigurationChanged`; the loaded `ExecutionControl`
coalesces these notifications and rereads all device tables. Added devices therefore
appear, edited titles/descriptions change, and deleted devices disappear without
reopening settings. Current unsaved switches of rows whose identity and number did
not change are preserved during the refresh. `DeviceEngine.UpdateInternalAsync`
compares the stored and incoming
`DeviceDto.Number`; changing the device number resets
`IsHardwareFailureSimulationEnabled` to `false`, while other edits preserve it.
For an enabled device every non-measurement Idle command,
including a `Retry`, fails deterministically. Measurement commands keep their
measurement-error flow and are not replaced by the hardware-error provider. The
simulated failure preserves the corresponding real contract: `false`, a failed
tuple/status, or the operation-specific exception path. Real execution never
enters this mechanism. The legacy `Execution.IsHardwareErrorSimulationMode`
column remains readable for schema compatibility but no longer gates the simulator.

Chassis, МКР and УКШ Idle flows preserve their device command contracts through
the same response processors used for real devices:

```text
Transport / target runtime manager
→ ChassisQueryExecutor / ModuleRelayControlQueryExecutor / DeviceBusCommutationQueryExecutor
→ DeviceProtocolEmulator.CreateChassis / CreateModuleRelayControl / CreateDeviceBusCommutation
→ ModeSelectingDeviceProtocol
  → Real: current device protocol
  → Idle: ChassisEmulatorProtocol / ModuleRelayControlEmulatorProtocol / DeviceBusCommutationEmulatorProtocol
→ existing runtime response models and validation
```

The emulator handles initialization (`1.0.0.0`), legacy device reset (`2.1.0.0`),
point group operations (`11.*`) and power-state queries. For МКР point cleanup,
runtime flows use `PointManager.DisconnectingAllPoint`, which sends the group
disconnect command and publishes «Отключение всех точек»; direct
`ConnectableManager.ResetAsync` is not used by those flows. Hardware-error
simulation returns an empty response and enters the existing retry/error contract.
The МКР emulator returns firmware-compatible JSON envelopes for bus, point,
verified point, group, meter and self-check commands. Runtime connection stores
are updated only after the existing response models accept the emulated answer.

EHT special case:

```text
EhtCommandExecutor.ShouldValidatePointConnections()
→ false only when ExecutionConfig idle is enabled
→ PairwiseFirstPointAltContext.ValidatePointConnections = false
→ PairwiseFirstPointCheckerAlt skips physical resistance/connectivity verdicts
→ no "Нет подключения точки" errors from those checks
```

Configuration existence and logical point/model validation may still run in idle;
only checks explicitly gated by idle are bypassed. Ordinary execution follows the
same path with gates enabled and performs real transport I/O.

### Transport details

- UDP: ports `8888 + last IP octet` output and `8800 + last octet` input unless
  explicit port. `UdpProtocol` serializes requests with a per-device semaphore and
  reuses one bound `UdpClient` while the endpoint is unchanged. Before each send it
  drains already queued datagrams without waiting, and accepts a response only from
  the configured device IP (the firmware may use a different source port). A receive
  timeout throws `DeviceNoResponseException` for MKR/UKSh/chassis, closes the socket
  and does not resend the command; MINT retains the legacy warning text.
  Local send failure `SocketError.NoBufferSpaceAvailable` (`10055`) closes the socket
  and performs exactly one retry after 50 ms; other transport failures and a failed
  retry become `DeviceTransportException` with the original exception preserved.
  There is no added delay on the normal successful path.
- UDP lifetime: `DeviceWithUdpIp.Dispose` releases the protocol when `DeviceCache`
  removes or replaces a runtime device. Changing `DeviceWithIP.ConnectionDetails`
  also disposes the old UDP protocol; applying the same address preserves it.
- TCP: persistent `TcpClient`/`NetworkStream`, reconnect on endpoint change or
  I/O failure; per-device semaphore.
- COM: `SerialPortCustom` serialized in `ConnectionDetails`; `ComProtocol` opens
  through `SerialPortExtensions.UsePort`, writes newline-terminated command and
  polls `ReadExisting`. `DeviceWithCOM` owns the resulting `SerialPort` and implements
  `IDisposable`: disposal closes and releases the port even when `Close` reports an error.
- USB: `UsbProtocol` delegates discovery/commands to `IUsbCommandHandler`;
  `UsbCommandHandler` includes B7783 and UPS/ViewPower branches; VISA branch clears and recreates
  its per-command session, while the B7783 watchdog leaves time for the inner VISA timeout.

### Equipment files

- contracts: `Ask.Core/Shared/Interfaces/DeviceInterfaces/`
- composition: `Ask.Device.Application/Composition/DeviceApplicationComposer.cs`
- adapters: `Ask.Device.Application/FunctionAdapters/`
- concrete devices: `Ask.Device.Runtime/Device/`
- managers: `Ask.Device.Runtime/Function/`
- Idle emulation for chassis, МКР, УКШ, multimeters and ППУ:
  `Ask.Device.Emulator/{Chassis,ModuleRelayControl,DeviceBusCommutation,Multimeter,BreakdownTester}/`;
  routing factory: `Ask.Device.Emulator/DeviceProtocolEmulator.cs`;
  protocol and Real/Idle regression tests: `Ask.Device.Emulator.UnitTests/`
- protocols: `Ask.Device.Communication/`
- persistence: `Ask.DataBase.Engine/Static/Devices/`, `Ask.DataBase.Provider/Services/Devices/`

## UI Architecture

### Dock window switcher

`UI/Windows/WpfDocking/Themes/Generic/DockControl.xaml` задаёт
`WindowSwitcher.Hotkey`: Ctrl+Tab для Native floating strategy, Ctrl+1 для Wpf.
`UI/Windows/WpfDocking/Windows/Docking/Primitives/WindowSwitcher.cs` регистрирует
class handlers `DockItem.KeyDown → OnKeyDown → new WindowSwitcher → Show` и
`UIElement.KeyUp → OnKeyUp → Close → DoClose`. Native показывает отдельное
прозрачное окно с владельцем; Wpf использует `FloatingWindowAdorner`.
`DoClose` активирует DockItem из DataContext сфокусированного элемента и удаляет
окно/adorner. Потеря фокуса внутри switcher также вызывает Close.

При штатном Ctrl+Tab отпускание Ctrl закрывает switcher. Ctrl+Shift+Tab при
открытии устанавливает `_keepOpen`: `OnKeyUp` оставляет окно открытым для работы
над оформлением. `OnPreviewKeyDown` закрывает этот режим по Enter или Esc через
тот же Close; потеря фокуса сохраняет штатный путь закрытия. Дополнительный режим
применяется только при Hotkey=Ctrl+Tab. Шаблон списка и предпросмотра находится в
`UI/Windows/WpfDocking/Themes/Generic/WindowSwitcher.xaml`.
Шаблон задаёт shell 520×390 DIP с заголовком выбранного документа, списками
`ActiveDocuments`/`ActiveToolWindows` слева и живым VisualBrush-предпросмотром
справа. Логический `FocusManager.FocusedElement.DataContext` связывает заголовок
и предпросмотр с DockItem сфокусированной кнопки. Кнопки файлов сохраняют
`DockCommands.Show` с `CommandTarget=DockItem`; отсутствующая группа служебных
окон скрывается. Предпросмотр показывает верхний левый фрагмент 320×300 DIP
через `VisualBrush.ViewboxUnits=Absolute`, масштабированный в карточку.
Шапка содержит только значок документа и его имя. Палитра
`WindowSwitcher*Brush` находится в `UI/Resources/Theme/dark.xaml` и `light.xaml`,
custom-темы наследуют её. Текст и выделение также используют `ModernDataGrid*Brush`.

> **Обязательное правило для новых изменений:** всю новую UI-функциональность —
> окна, диалоги, controls, ViewModels и связанные UI-services — создавать в проекте
> `Ask.UI`. Проект `UI` является legacy-слоем: добавлять в него новую функциональность
> запрещено. Его допустимо изменять только минимально для подключения компонентов из
> `Ask.UI` к существующим legacy entry points. Наличие вызывающего View/обработчика в
> `UI` не является основанием размещать там новый UI-компонент.

`MainWindow` is shell and menu host. `MainWindowViewModel` exposes File,
Translation, Run, Metrology, Test, SelfTest, Settings, Admin and Window ViewModels.
Their services generally route operations into `MultiWindowService`.

<a id="pluggable-text-search"></a>
### Подключаемый поиск текста

**Назначение и контракты.** `Ask.Core/Shared/Interfaces/UiInterfaces/ITextSearchTarget.cs`
определяет получение неизменяемых `SearchDocument(Id, Title, Text)`, подсветку
`HighlightSearchResults(matches, current)` и переход `NavigateToSearchResult(match)`.
ID непустые, уникальны в компоненте и не зависят от заголовка. Дополнительный
`IReplaceTextSearchTarget.ReplaceSearchResult` разрешает замену; без него строка
замены недоступна. `TextSearchQuery` задаёт буквальный запрос, регистр и целое слово;
`TextSearchMatch` содержит ID документа, offset/length, строку (1-based) и колонку (0-based).

**Общий алгоритм и сессия.** `Ask.Core/Services/TextSearch/TextSearchEngine.cs`
→ `Find(documents, query, token)` → `Regex.Escape` / `\b` / `RegexOptions.IgnoreCase` / `EnumerateMatches`
→ неперекрывающиеся совпадения по полному тексту, включая многострочные запросы;
координаты учитывают CRLF/LF/CR. EnumerateMatches не создаёт Match/Group на каждое
совпадение. При нескольких документах суммарным объёмом от 1 млн символов поиск
разделяется по документам через Parallel.For (не более 4 workers), порядок результатов
сохраняется. Отмена проверяется между совпадениями и при подсчёте координат.
Зависимости от WPF и редактора отсутствуют.
`TextSearchSession.SearchAsync` получает снимки в вызывающем UI-потоке, сравнивает
с прошлым запросом/снимками, выполняет изменившийся поиск в `Task.Run`, отменяет
предыдущий запрос и после await применяет только актуальный результат. Сессия
вызывается из UI SynchronizationContext: callback подсветки/перехода возвращается
в этот контекст. Next/Previous циклически обходят выбранные документы, FindAll
сохраняет текущий индекс для неизменившегося запроса. Изменение текста или области
пересчитывает совпадения. ReplaceAll изменяет диапазоны в обратном порядке;
после любой замены снимки и результаты пересчитываются. Dispose отменяет запрос
и очищает только поиск, не владеет компонентом. Сессия создаётся явно, без DI.

**Подключение WPF.** `Ask.UI/Shared/Search/SearchTarget.cs`: attached property
`SearchTarget.Target`, реализация интерфейса самим компонентом либо DataContext.
`Resolve` предпочитает подключение элемента с фокусом внутри активного компонента,
затем проверяет корень. `MultiWindowControl.GetActiveSearchTarget` получает видимый
workspace control; для `TextEditorContainer` проверяет содержимое активного DockItem.
`MultiWindowService.GetActiveSearchTarget` экспортирует его в MainWindow.

**Состояние UI.** Прежнее окно `SearchWindow` удалено перед переработкой интерфейса.
Новая визуальная панель `Ask.UI/Features/TextSearch/Views/SearchPanelWindow.xaml(.cs)` открывается через Ctrl+F и «Файл → Поиск»: FileViewModel.SearchFileCommand → FileService.ShowSearchPanel → MainWindow.Search.cs.ShowSearchPanel. Ширина окна — 500 DIP (уменьшается на узком владельце); высота — 64 DIP. Компактная разметка задана в конечных размерах без масштабирования всей панели; контуры имеют толщину 1 DIP, включены layout rounding и стандартное сглаживание векторных границ. Shell сохраняет чёрную тень и получает мягкую адаптивную внешнюю подсветку от ForegroundColor: светлую в тёмных темах и тёмную в светлых. Панель центрируется под TopPanel и следует за владельцем. Повторное открытие фокусирует поле; Esc/крестик и смена роли закрывают окно. Подписки освобождаются при Closed. Шестерёнка открывает/закрывает SettingsPanel, подсвечивается при раскрытии; высота окна подстраивается через SizeToContent.Height. Панель содержит замену, переключатели регистра/целого слова/regex, область (все открытые или текущий документ), поиск в выделении и сброс параметров. Параметры сохраняются при сворачивании в пределах экземпляра окна; сброс очищает замену и возвращает исходные значения, не меняя запрос. Поиск/замена подключены: SearchPanelWindow.Search.cs → awaitable callbacks MainWindow.Search.cs → MultiWindowControl.SearchData/ReplaceData (Task) → кэшированный TextSearchManager редактора и транслятора. Новые области UI «все/текущий» отображаются в legacy индексы 1/0. Подключённые компоненты используют прежнюю TextSearchSession и свои области; сравнение допускает только чтение, выбор стороны сохраняется через ITextSearchScopeProvider. Стрелки, Enter/Shift+Enter и F3/Shift+F3 выполняют циклическую навигацию: после последнего совпадения переходят к первому, перед первым — к последнему, включая обход всех открытых документов без предупреждения об окончании и без диалогов для документов без совпадений; F3 и Esc также перехватываются главным окном, Alt+R/Alt+A в панели выполняют замену/замену всех. SearchProgressChanged обновляет счётчик редактора; сессия компонента обновляет собственный счётчик. Закрытие отменяет сессию, очищает подсветку и освобождает подписки. Пустой запрос очищает подсветку. Операции сериализованы; замена проверяет, что активный редактор и текст не изменились за время фонового поиска. «Найти все» открывает ResultsPanel внутри той же панели — под строкой поиска либо под раскрытыми настройками. SearchPanelWindow.Results.cs вызывает TextSearchSession.FindAll для адаптеров или EditorFindAllAsync → MultiWindowControl/MultiEditorControl → TextSearchManager.FindAllForPanelAsync для редактора/транслятора. Последний использует снимки с уникальными ID на запрос и TextSearchEngine, не открывает прежнюю таблицу в workspace. SearchPanelResult хранит файл, строку, выделенный фрагмент и безопасный callback перехода. Таблица показывает пять строк на страницу, до четырёх кнопок страниц и общий счётчик; заголовок сворачивает только тело результатов. Выбор строки проверяет актуальность снимка и выбирает точное совпадение; TextSearchSession.SelectMatch синхронизирует индекс дальнейшей навигации. При изменении текста результат отклоняется с предложением обновить поиск. Изменение запроса, регистра или режима целого слова очищает поисковые маркеры и таблицу; смена области сбрасывает сессию, замена скрывает устаревшие строки. Очистка поисковой подсветки проходит по всем контейнерам и сохраняет историю замен до закрытия. Regex работает через TextSearchQuery.UseRegex и Regex с тайм-аутом 500 мс. Поиск в выделении доступен legacy-пути редактора: MultiWindow.CaptureSearchSelection захватывает выделение при открытии панели, SelectionOnlyOption включает ограничение; прямые ITextSearchTarget-компоненты используют собственные области и этим режимом не управляются.
**Быстрые переходы редактора.** `UI/Components/MultiEditorMethods/TextSearchManager.Navigation.cs`
обслуживает Next/Previous, FindAllForPanelAsync и ReplaceCachedAsync через общий индекс.
Кэш привязан к экземпляру редактора, TextDocument.Version и TextSearchQuery; при смене
документа/запроса или закрытии окна отменяются незавершённые вычисления. Только изменённые
документы создают строковые снимки и проходят фоновый TextSearchEngine. Неизменённые
совпадения и строки таблицы переиспользуются. SearchPanelResultCollection материализует
только запрошенные страницы (кэш до 64 строк); переход к далёкой странице не
перечисляет предыдущие результаты, а выбор строки использует готовый ResultIndex. Документы различаются по экземплярам,
поэтому одинаковые имена файлов не смешивают поиск и замены. Старт от каретки вычисляется
бинарным поиском, следующие шаги используют готовые индексы и общий счётчик всех файлов.
Caret.BringCaretToView прокручивает только при необходимости, без двойного центрирования
и явного Focus редактора при каждом шаге. Массовая замена идёт с конца каждого документа внутри RunUpdate
(одна группа Undo), история замен и подтверждение/отмена рамок сохраняются.
`MultiEditorControl.ReplaceWordData` делегирует в ReplaceCachedAsync; прежние менеджеры
и legacy-таблица остаются для обратной совместимости, новая панель их не создаёт.

**Сравнение файлов.** `FileCompareSelectionControl.Search.cs` реализует
ITextSearchTarget: снимки активного сравнения имеют ID `source`/`target`.
Дополнительный `ITextSearchScopeProvider` задаёт подпись «Обе панели» и хранит
`SelectedSearchDocumentId` в экземпляре вкладки сравнения. Выбор области подключён к SearchPanelWindow.Search.cs и сохраняется в ITextSearchScopeProvider.
`HighlightSearchResults` → `ApplySearchRanges` → диапазоны в `DiffLineViewModel.SearchRanges`
→ INotifyPropertyChanged → `DiffTextHighlight.SearchRanges` → пересборка Run по
общим границам различий и поиска. Поиск голубой, текущий результат ярче; при
пересечении с изменёнными символами сохраняется жирное начертание и добавляется
подчёркивание. Очистка восстанавливает исходную раскраску diff. Пустые позиции
DiffPlex не ищутся. `NavigateToSearchResult` → OriginalLineNumber → общая пара
→ ScrollIntoView → TextPointer.GetCharacterRect / BringIntoView для перенесённого текста.
`ComparisonSearchIndex.cs` хранит карту подсветки сравнения. Неизменившиеся matches переиспользуют карту совпадение → диапазоны строк:
при навигации меняется только IsCurrent у прежнего и нового совпадения. Карта
(docId, номер строки) → индекс исключает линейный поиск нужной строки; UpdateLayout
вызывается только при создании виртуализированного контейнера. Замена в сравнении
недоступна. Переключение ActiveComparison очищает старые диапазоны;
следующий запрос использует актуальную пару документов.

**Проверка.** `Ask.UI.UnitTests/Services/TextSearch/`: буквальный поиск, параметры,
координаты/переводы строк, одинаковые заголовки, области, обновление снимков,
отмена, замена, подключение адаптера и совмещение подсветки WPF.
Инструкция следующего подключения: `docs/architecture/text-search.md`.

<a id="file-comparison-ui"></a>
### Сравнение открытых файлов

Пункт `File.CompareFileCommand` в меню «Файл» показывается только при активном
текстовом редакторе и не менее чем двух открытых редакторах. Маршрут:
`MainWindow/Events/UiEventsBinder.OnTextEditorActive/OnTextEditorActivated`
→ `UpdateCompareMenuVisibility` → `MainWindow.xaml compareMenuItem`
→ `FileViewModel.CompareFileCommand` → `MainWindow/Services/FileService.CompareFileAsync`
→ `MultiWindowService.GetOpenTextEditors` → `WorkspaceService.AddControl`
→ `Ask.UI.Features.FileComparison.Views.FileCompareSelectionControl`.
Control получает актуальные `OpenTextEditorDescriptor` через provider, позволяет
выбрать исходный документ и один или несколько документов назначения, запускает
сравнение в `Task.Run` с `CancellationTokenSource` и показывает каждый результат
в отдельной вкладке с синхронизированной прокруткой двух панелей. Diff строится
`DiffPlex.DiffBuilder.SideBySideDiffBuilder.Diff` с учётом пробелов и регистра;
`DiffPiece` преобразуется в локальную модель раскраски строк; пробелы и регистр
считаются значимыми. Это сравнение
содержимого открытых вкладок, не файлов, повторно читаемых с диска.
`FileDiffEngine.Compare` передаёт `Differ.Instance` и `CharacterChunker.Instance`
в `SideBySideDiffBuilder.Diff`, получая посимвольные `DiffPiece.SubPieces` внутри
изменённых строк. `BuildSegments` исключает пустые позиции и объединяет соседние
символы с одинаковым состоянием в `DiffTextSegment(Text, IsChanged)`; неизменённые,
добавленные и удалённые строки содержат один обычный фрагмент.
`DiffLineViewModel.Segments` → attached property `DiffTextHighlight.Line`
(`Ask.UI/Features/FileComparison/Views/DiffTextHighlight.cs`) → `TextBlock.Inlines`
из `Run`. Callback очищает старые Inlines при смене модели, включая recycling
виртуализированных контейнеров. Изменённые символы имеют насыщенный жёлтый фон
и жирное начертание. `DiffPresentation` задаёт изменённым строкам с обеих сторон
светло-жёлтый фон и маркер `~`, удалённым — красный и `-`, добавленным — зелёный
и `+`. Палитра различий фиксирована и контрастна в обеих темах; фон обычных строк
и пустых позиций продолжает использовать ресурсы текущей темы.
Верхнее табло `FileCompareSelectionControl.xaml` показывает агрегаты всех результатов:
`ComparedFilesCount`, `AddedLinesCount`, `RemovedLinesCount`, `ModifiedLinesCount`.
`NotifyComparisonStatisticsChanged` обновляет привязки после завершения сравнения
и очистки результатов; до первого сравнения счётчики равны нулю. Подробная
`ComparisonSummary` доступна в подсказке карточек. Табло использует динамические
ресурсы существующих светлой и тёмной тем и общий `FileDocumentIcon`.
Панели результатов имеют одинаковые заголовки высотой 74 DIP с именем и путём
документа; пути берутся из `ActiveComparison.SourceFile/TargetFile.FilePath`.
`FileComparisonResult.Rows` объединяет одинаковые по индексу `SourceLines` и
`TargetLines` в `DiffRowViewModel(Source, Target)`, включая пустые позиции DiffPlex.
Конструктор проверяет равенство числа строк обеих сторон. Единственный
`ComparisonRowsListBox` привязан к `ActiveComparison.Rows`; `DiffRowPairTemplate`
отображает обе стороны в одной строке Grid. Высота пары определяется максимумом
высот её ячеек, поэтому перенос текста с любой стороны сохраняет выравнивание.
`DiffLineTemplate` использует `TextWrapping=Wrap`: переносит слова, а длинные
фрагменты без пробелов разбивает по доступной ширине. Горизонтальная прокрутка
отключена через `HorizontalScrollBarVisibility=Disabled`; вертикальная общая,
отдельная синхронизация двух ScrollViewer больше не требуется.
`CompareLinesListStyle` сохраняет виртуализацию Recycling с прокруткой в пикселях
и тематическую вертикальную полосу прокрутки. Заголовки и фон панелей находятся
в общем Grid; справа зарезервирована ширина общей полосы прокрутки, чтобы ширины
левой и правой ячеек совпадали с заголовками.
`FileCompareSelectionControl.Zoom.cs`: `CompareLinesListStyle.PreviewMouseWheel`
→ `DiffLines_PreviewMouseWheel` → `ZoomDiffText` меняет общий `DiffFontSize`
на 1 пункт в диапазоне 12–48, как текстовый редактор. Ctrl + колесо помечается
обработанным; обычное колесо сохраняет прокрутку. Вместе с текстом масштабируются
номера, маркеры и ширина их колонки. `DiffRowHeight` (22 DIP при шрифте 14)
задаёт `LineHeight` текста и `MinHeight` контейнера/ячейки; фактическая высота пары
увеличивается при переносе. Масштаб сохраняется при переключении результатов.
`ComparisonTabControl` снизу правой панели переключает `ActiveComparison`,
показывается только при нескольких результатах и рисует только заголовки вкладок.
Общая нижняя строка Grid резервирует высоту вкладок сразу для обеих панелей.
Ключевые файлы: `MainWindow/MainWindow.xaml`, `MainWindow/Events/UiEventsBinder.cs`,
`MainWindow/ViewModels/FileViewModel.cs`, `MainWindow/Services/FileService.cs`,
`Ask.UI/Features/FileComparison/Views/FileCompareSelectionControl.xaml(.cs)`;
`Ask.UI/Ask.UI.csproj` ссылается на пакет `DiffPlex`.

`MainWindow` рисует общий фон окна через тематический `EmptyBackgroundBrush`.
Корневой `Grid`, верхняя/нижняя панели и фон полосы вкладок `MultiWindowControl` поверх него прозрачны;
верхняя и нижняя панели прилегают к краям рабочей области: Margin=0,
без внешней обводки и скруглений. Внутренние отступы меню/кнопок и перетаскивание
через `TopPanel_PreviewMouseLeftButtonDown` сохранены.
`EmptyWorkspaceView` отображает содержимое без собственного фонового градиента и
декоративных оверлеев. Центральный блок — текст без плашки и DropShadowEffect:
часы Manrope 72 SemiBold с табличными цифрами, дата 20 и подсказка 16. Текст использует
ForegrounfBrushes/ForegrounfBrushes85 текущей темы для читаемости на светлом и тёмном фоне.
Существующий `ApplicationClockService.TimeChanged → EmptyWorkspaceView.OnClockTimeChanged
→ Dispatcher / UpdateCurrentDateTime → CurrentDateTime → DateTimeToStringConverter`
обновляет часы/дату; AnimateMainClock сохраняет плавную смену текста через TimeGhostText,
без свечения. Подписка включается на Loaded и удаляется на Unloaded.
`EmptyWorkspaceView.OpenFileButton` — кликабельная надпись «Откройте файл, чтобы начать работу»
под датой, без отдельной дублирующей кнопки. Использует локальный плоский шаблон без теней:
прозрачное обычное состояние, мягкая тематическая подложка при наведении/нажатии
и контур при клавиатурном фокусе. Кнопка привязана к
`File.OpenFileCommand` из DataContext shell через MultiWindowControl (DataContext не заменяется).
Маршрут совпадает с меню/Ctrl+O: `FileViewModel.OpenFile → FileService.OpenFileAsync →
проверка _isLockedProvider → OpenFileDialog (Multiselect) → OpenFileWithLegacyConversion →
MultiWindowService.EditorDocumentService.OpenFile`.
Последние три файла хранит `FileDialogSettings.RecentFiles` в прежнем
`Settings/fileDialogSettings.yaml`: `LastDirectoryService.RememberFile/GetRecentFiles`
сохраняют порядок MRU, исключают повторы без учёта регистра и отсутствующие файлы;
SaveLastDirectory сохраняет историю. Успешные ветки `UI.Services.FileManager.FileOpenService.OpenFile`
(новый/уже открытый редактор и сохранённый протокол) записывают фактический путь документа,
а `MainWindowProgram.Services.FileService.OpenLinkedResultProtocol` — путь итогового протокола.
Для OPK-конверсии история содержит открытый OPKW. Ошибки записи истории логируются и не
превращают успешное открытие в ошибку. EmptyWorkspaceView.RefreshRecentFiles на Loaded /
IsVisibleChanged загружает FileInfo[] для RecentFilesList; пустой список скрывает панель.
Клик → FileViewModel.OpenRecentFileCommand → FileService.OpenFileAsync(string) → прежний
pipeline открытия с проверкой блокировки, конверсиями и обработкой ошибок.
Скругление подсветки пунктов меню задают `StyleMenuItem`
в `UI/Resources/Theme/dark.xaml` и `light.xaml`; custom-темы наследуют эти стили.

### Главное меню и адаптивная верхняя панель

Единственное дерево главного меню объявлено в `MainWindow/MainWindow.xaml`.
Локальный словарь `MainWindow/Resources/MainMenuStyles.xaml`, подключённый в
`Window.Resources`, переопределяет только меню shell: `StyleMenuItem` выбирает шаблон
по `MenuItem.Role`, `SideMenuItemStyle` наследует его, `SeparatorMenuStyle` оформляет линии.
TopLevelHeader/TopLevelItem в обычном состоянии прозрачны, без теней и обводки;
`IsHighlighted`/`IsSubmenuOpen` добавляют мягкую тематическую заливку. Режим иконок с пустым
Header сохраняется через отдельный ContentPresenter для Icon. Выпадающие панели используют
`PART_Popup`, Fade, скругление 12, тень и MenuScrollViewer; верхние открываются снизу,
SubmenuHeader — справа. Строки выделяются через IsHighlighted/IsSubmenuOpen, горячие
клавиши приглушены; маршрутизация команд и горячих клавиш остаётся у MenuItem/MenuHotkeyBinder.
Правый блок панели использует локальный `WindowActionButtonStyle`: объёмные тени,
VSM-состояния Normal/MouseOver/Pressed/Disabled, масштаб наведения и утопленное нажатие.
Цвет поверхности/иконок берётся из существующих `BackgroundBrushes`/`ForegrounfBrushes`.
Тематические `TopPanelButtonHighlightOpacity` и `TopPanelButtonBevelBrush` в базовых
`UI/Resources/Theme/dark.xaml`/`light.xaml` усиливают блик и тонкую обводку только в тёмных
темах; custom-темы наследуют параметры. При наведении обводка усиливается, при нажатии исчезает.
`CurrentUserButtonStyle` наследует этот шаблон и задаёт размеры/отступы профиля и отчёта.
Нижняя `BottomPanel` имеет высоту 46, Margin=0, без внешней рамки и скругления;
фон по-прежнему задаёт `StateEventsBinder.ApplyMainPanelBackground`, включая индикацию питания.
Кнопка терминала 32×32 с иконкой 18 использует
тот же `WindowActionButtonStyle` и вертикально центрируется. Её маршрут:
`Button.Click → MainWindow.TerminalButton_Click → ConsoleVisibilityController.ToggleConsole`;
DrawerHost блокирует действие, а StateEventsBinder показывает кнопку только при console access.
`InfoBadge` оформляет сообщения слева как плашку высотой 32, Manrope 13 и цветную
точку с Fill/Opacity, связанными с `InfoBlock.Foreground/Opacity`. Плашка скрывается
при пустом тексте. Столбец сообщений имеет ширину `*`, сведения редактора — `Auto`:
длинный текст сокращается через CharacterEllipsis, полный текст доступен в ToolTip.
Маршрут сохранён: `MessageEventAdapter → EventAggregator →
ApplicationInitializer.SubscribeToMessageEvents → MessageHandler.SetErrorMessage /
SetWarningMessage / SetInfoMessage / ClearMessage → SetMessage → Dispatcher →
ApplyMessage → InfoBlock.Text/Foreground`. `GuiInitializer.Apply` связывает
`MainWindow._infoBlock` с именованным TextBlock; автоматическое исчезновение выполняет
прежний `MessageHandler.Timer_Elapsed`. Цвета ошибок/предупреждений не изменены.
Масштаб текста редактируемых ПК отображается и вводится в `StatusBarControl`.
`TextEditorUI.Zoom` синхронизирует открытые редакторы, а `EditorZoomSettings` хранит
последнее значение в `UiLayouts` с ключом `("control-program-editor-zoom", роль)`.
100% соответствует штатному размеру текста; Ctrl+колесо использует прежний шаг.

Сведения редактора отображает `UI/Controls/StatusBarControl.xaml`: строка, столбец и число
строк разделены тонкими линиями, подписи приглушены, значения выделены. DataContext —
`MainWindowProgram.ViewModels.TextEditorStatusViewModel`; `UiEventsBinder.OnTextEditorActivated`
инициализирует показатели, Caret.PositionChanged/TextChanged обновляют их. Кнопка кодировки
привязана к EncodingName и ToggleEncodingCommand (ЛКМ UTF-8/DOS); ПКМ проходит через
`StatusBarControl.EncodingButton_MouseRightButtonUp → ChangeEncodingCommand` и открывает
существующий список. `ChangeEncodingMouseCommand.Execute` подключает к ContextMenu
`MainWindow/Resources/MainMenuStyles.xaml` и применяет `ShellContextMenuStyle`: скруглённая
панель с тенью, ограничение высоты и MenuScrollViewer; строки используют существующий
`StyleMenuItem` с компактными отступами. Состав списка и обработчики выбора кодировки
сохранены. `ToggleEncodingCommandImpl.Execute` выбирает UTF-8/CP866 по
`TextEditorModel.Encoding` активной вкладки. Ручное переоткрытие использует выбранную
кодировку без автоопределения BOM. Видимость блока сохраняет
`EditorEvents.TranslatorActive`.

Открытие файлов в редакторе через `UI/Services/FileManager/FileOpenService.cs`
(`ReadRawFileContent`) и просмотр связанных протоколов через
`MainWindow/Services/FileService.cs` (`ReadSavedProtocolText`) используют
`UI/Services/EncodingService.cs` (`ReadFile` → `Decode`).
Зашифрованные протоколы передают детектору расшифрованные байты. Детектор проверяет
BOM UTF-8/16/32, строго валидирует UTF-8, учитывает каталог резервных копий,
сравнивает признаки искажённого текста и при неоднозначности использует кодировку
по умолчанию для расширения. Выбранная кодировка передаётся в `OpenNewFile` →
`TextEditorModel.Encoding` → строка состояния и сохранение форматов, которые
используют кодировку документа. `SaveFileManager.SetBackup` пишет UTF-8 без BOM.
Индикатор раскладки `UI/Components/KeyboardLayoutComponent.xaml` — кнопка 44×32 с
`WindowActionButtonStyle`, шрифтом Manrope и общими состояниями наведения/нажатия.
`LayoutButton.Click → LayoutButton_Click → SwitchToNextInputLanguage → ActivateLanguage`
перебирает `InputLanguageManager.Current.AvailableInputLanguages` и вызывает Win32
`LoadKeyboardLayout/ActivateKeyboardLayout`. `InputLanguageChanged → UpdateLayoutDisplay`
обновляет двухбуквенный код языка. Размещается как `LanguageBlock` в нижней панели.
Слева от RU/EN `CapsLockBadge` показывает CAPS только при `Keyboard.IsKeyToggled(Key.CapsLock)`.
`KeyboardLayoutComponent.Loaded` обновляет состояние, подписывается на InputLanguageChanged
и запускает DispatcherTimer 250 мс → UpdateCapsLockIndicator; Unloaded останавливает таймер
и удаляет подписку. Ширина компонента Auto: выключенный CAPS не занимает места.
`UI/Controls/DateTimeControl.xaml` размещает часы и дату в общей кнопке 106×32 с
`WindowActionButtonStyle`: время Manrope 13 SemiBold, дата 11 с приглушённым цветом.
`DateTimeButton.Click → DateTimeButton_Click → CalendarPopup.IsOpen` открывает календарь
над кнопкой; деактивация приложения закрывает его. `TimeControl.Loaded → UpdateClock /
SubscribeToClock → ApplicationClockService.TimeChanged → OnClockTimeChanged → Dispatcher /
UpdateClock` обновляет время и анимирует смену текста. `TimeControl.ChangeDate →
DateTimeControl.Time_ChangeDate → Date.Text` обновляет дату; `TimeControl.Unloaded`
отписывается от часов. `TimeControl`/`DateControl` связывают шрифт текста с FontFamily
своего UserControl, сохраняя WinstonMedium по умолчанию для других размещений.
Общий `UI/Controls/Calendar/CalendarControl.xaml` использует Manrope, тематическую
скруглённую поверхность и локальный `CalendarActionButtonStyle` с тем же объёмным
шаблоном/VSM, что кнопки shell; локальный стиль доступен также в DailyReportDateWindow.
Сетка `DaysList` содержит 42 дня: текущий день отмечен контуром/точкой, выбранный —
тематической заливкой, соседний месяц приглушён; hover/press анимируют масштаб.
`CalendarViewModel` и `CalendarDayAvailability` объявлены в `CalendarDay.cs`:
PrevMonthCommand/NextMonthCommand → ChangeMonth → BuildCalendar; TodayCommand →
GoToToday; SelectDateCommand → SelectDate → BuildCalendar/NotifyHeaderChanged →
SelectedDateChanged → CalendarControl.SelectedDateChanged. AvailabilityProvider
используется при BuildCalendar и сохраняет индикаторы None/Partial/Complete в экспорте.

<a id="calendar-notes"></a>
#### Общие заметки календаря

`DateTimeControl.xaml` включает `CalendarControl.NotesEnabled=True`; по умолчанию
свойство выключено, поэтому `DailyReportDateWindow` остаётся только выбором даты.
Заметки общие для всех ролей установки: роли не фильтруют чтение и CRUD.
`CalendarNote` (`Ask.Core/Services/Calendar/CalendarNote.cs`) содержит Guid Id,
локальную календарную Date, необязательный Title, обязательный Text и IsCompleted (по умолчанию false для старого JSON).

Кнопка `TodayTasksButton` перед выгрузкой отчёта в `MainWindow/MainWindow.xaml`
использует `Ask.UI/Shared/Components/Icons/ChecklistIcon.xaml` (SemiIconChecklistStroked,
лицензия `Semi.Avalonia.LICENSE.txt`). Кнопка со списком и галочками видна постоянно. Список содержит все записи текущей даты
`ApplicationClockService.CurrentDateTime.Date`, невыполненные сверху, выполненные снизу.
Бейдж 1–9/9+ считает только невыполненные и скрывается при нуле. Пустой день
показывает «На сегодня дел нет»; завершение последнего дела не закрывает popup.
`MainWindow/MainWindow.TodayTasks.cs`: InitializeTodayTasks → Loaded/Activated,
DispatcherTimer (30 с) и CalendarNoteService.Changed → Dispatcher.BeginInvoke →
RefreshTodayTasksAsync → Task.Run → CalendarNoteService.Load → WithLock/Read
→ фильтр Date.Date → OrderBy(IsCompleted) → согласование ObservableCollection по Id
через Insert/Move/Replace/Remove → TodayTasksList/TodayTasksCount/TodayTasksEmpty.
Timer учитывает смену дня и изменения файла другим процессом; Changed обновляет
окна текущего процесса сразу после File.Move в Write (событие приходит с потока записи).
Closed останавливает timer и снимает подписку. Deactivated/Esc закрывают popup.
TodayTasksButton_Click повторно загружает записи и открывает popup под кнопкой;
TodayTaskCompleted_Click → Task.Run → SetCompleted → WithLock → Read/поиск Id →
изменение только IsCompleted → Write → обновление списка; отметку можно снять в popup.
После анимации выполненная карточка перемещается вниз, без замены ItemsSource. Ошибка загрузки/сохранения логируется и показывается в popup;
ошибка сохранения возвращает checkbox в исходное состояние, файл не очищается.
`UI/Resources/Styles/TaskCompletionStyle.xaml` — отдельный TaskCompletionCheckBoxStyle:
тёмный квадрат, зелёная рамка и галочка через NotificationSuccessIconBrush.
CalendarControl и MainWindow подключают словарь локально. `TaskTitle.cs` — Grid с
TextBlock и StrikeOverlay; IsCompleted связан с IsChecked checkbox. Изменение после
Loaded анимирует StrikeProgress 0↔1 за 250 мс; Loaded задаёт конечное состояние без
анимации. Геометрия строк берётся через FormattedText.BuildHighlightGeometry с текущими шрифтом, шириной и DPI, кэшируется и
сбрасывается при изменении текста/шрифта/размера. Линия учитывает переносы; заголовок
и тело карточки приглушаются, тело не зачёркивается. Completion_Click передаёт
animateCompletion=true в RunStorageAsync: Task.WhenAll(storage, Task.Delay(250))
сохраняет анимацию; весь календарь не отключается. Completion_Click меняет DataContext
только выбранной строки и заменяет/перемещает её в ObservableCollection, без
RefreshNotes/пересоздания ItemsSource и календарных кнопок. Календарь также группирует
невыполненные сверху, выполненные снизу.
_busy защищает от повторных операций; ошибка возвращает галочку без замены карточек. Для TodayTasks аналогичный
барьер и _todayCompletionInProgress откладывают RefreshTodayTasksAsync, включая уже
начатую загрузку, до окончания анимации. У TodayTasks временно отключается hit testing списка без смены IsEnabled/disabled-цветов.
Ошибка возвращает checkbox в исходное состояние и сохраняет сообщение после reload.

В календаре Completion_Click также вызывает SetCompleted/Load/RefreshNotes; выполненные
записи остаются видимыми и отметку можно снять. Редактор сохраняет IsCompleted.
Смена completion не перезаписывает заголовок/текст, обновлённые другим экземпляром.

Потоки (`UI/Controls/Calendar/CalendarControl.xaml.cs`):

- IsVisibleChanged (при открытии) → ReloadAsync → RunStorageAsync → Task.Run →
  CalendarNoteService.Load → WithLock → Read → JSON deserialize/validation →
  RefreshNotes → NotesProvider/BuildCalendar (NoteCount/NoteCountCaption) + UpdateNotesList.
- SelectDateCommand → CalendarViewModel.SelectDate → SelectedDateChanged →
  UpdateNotesList → ShowNotes (если NotesEnabled); подтверждение сбрасывается, редактор сохраняет черновик и дату.
- AddNote_Click / EditListNote_Click → BeginEdit → встроенные поля даты, заголовка и текста;
  Полный текст показывается непосредственно в карточке; отдельного экрана просмотра нет.
  NoteDate использует локальный DatePicker-шаблон: единая поверхность, центрированный
  PART_TextBox и CalendarIcon в PART_Button; PART_Popup сохраняет штатный выбор даты.
  SaveNoteButton/CancelEditButton — ✓/× с подсказками и AutomationProperties.Name.
- SaveNote_Click → проверка даты/текста → CalendarNoteService.Save → WithLock →
  Read текущих записей → обновление по Id → Write временного JSON → File.Move(overwrite)
  → Load → EndEdit/RefreshNotes. CancelEdit_Click отменяет черновик.
- EditIcon → EditListNote_Click → BeginEdit выбранной записи.
- TrashDeleteIcon → DeleteListNote_Click → RowActions заменяется на RowConfirmation
  (✓/× на том же месте карточки, без вопроса) → ConfirmDelete_Click →
  CalendarNoteService.DeleteAndGet → WithLock → Read/удаление по Id/Write →
  фактический снимок удалённой записи + Load → RefreshNotes → стек _deletedNotes.
  UndoDeleteButton («Отменить») в фиксированной нижней строке доступна 8 секунд:
  _undoTimer сбрасывается каждым удалением/отменой; несколько удалений отменяются LIFO.
  UndoDelete_Click → CalendarNoteService.Restore → WithLock → Read → проверка отсутствия Id
  → добавление снимка/Write → Load/RefreshNotes. При существующем Id запись не заменяется.
  Ошибка восстановления сохраняет снимок для повторной попытки и сообщение об ошибке.
  ExpireUndo/Unloaded очищают стек; отмена не сохраняется между запусками приложения.
  Footer имеет постоянную высоту 24, чтобы появление кнопки не сдвигало содержимое.
  CancelDelete_Click → ResetDeleteConfirmation возвращает карандаш и корзину.
  Смена дня, обновление списка, начало редактирования сбрасывают подтверждение.


Хранилище `Settings/calendarNotes.json` относительно `AppContext.BaseDirectory`;
`CalendarNoteService` создаётся непосредственно календарём, без DI. Именованный Mutex
по полному пути сериализует read-modify-write между экземплярами приложения
(таймаут 5 с). File I/O и ожидание mutex выполняются вне UI thread; календарь на время
загрузки, сохранения редактора и удаления отключает ввод; смена отметки выполнения
использует _busy/hit testing/обработчик клавиатуры без переключения IsEnabled всего контрола. Повреждённый/некорректный JSON не заменяется пустым списком.
IOException/InvalidDataException/UnauthorizedAccessException/JsonException → NotesStatus + повторная
загрузка; редактор при ошибке сохраняет введённый текст. Новая запись сохраняет Id
между повторными попытками. Заголовок до 200, текст до 20000 символов в UI.
При закрытии popup черновик остаётся в его экземпляре до отмены/сохранения;
перезапуск приложения несохранённый черновик не восстанавливает.

Счётчик NoteCountBadge — контрастный бейдж справа сверху на дне: 1–9, затем «9+»;
при нуле скрыт. NotesProvider возвращает число записей для даты, отдельно от Availability.
Все поверхности используют DynamicResource текущей темы и CalendarActionButtonStyle.
При открытии DateTimeControl показывается только CalendarSurface шириной 352;
DateTimeButton_Click → PrepareForOpenAsync → HideNotes/ReloadAsync.
IsVisibleChanged также загружает данные при самостоятельном размещении контрола.
Выбор даты → ShowNotes расширяет общий
popup до 704: NotesSurface с отдельной рамкой слева, CalendarSurface справа.
NotesSurface имеет автоматическую высоту списка (MinHeight=180, MaxHeight=534);
BeginEdit задаёт Height=534, EndEdit возвращает Auto. NotesHeading — «d MMMM» (ru-RU),
NotesCountText — число с формой «заметка/заметки/заметок». Карточки получают мягкую
подложку при наведении. NotesStatus — нижняя строка вместо NotesHint; ShowStatus
запускает DispatcherTimer на 4 с для успеха, ошибки сохраняются. HideNotes/Unloaded
останавливают таймер; пустые сообщения не резервируют место над карточками.
PreviewKeyDown: Esc отменяет подтверждение → редактор → закрывает заметки →
CloseCalendarRequested (DateTimeControl закрывает popup); Ctrl+Enter сохраняет редактор.
CloseNotes_Click → HideNotes оставляет календарь открытым. CalendarLayout.Height=554
постоянна в режиме заметок: раскрытие редактора не меняет вертикальный размер popup.
DateTimeControl.CalendarPopup использует CustomPopupPlacementCallback:
x=targetWidth-popupWidth, y=-popupHeight плюс VerticalOffset=-8; правая граница закреплена у часов,
расширение происходит влево. CalendarSurface и NotesSurface выровнены по нижнему
краю: короткий календарь остаётся рядом с часами, высокая панель заметок растёт вверх.
На границах рабочего экрана WPF может корректировать размещение.
Переключение даты обновляет панель, при новом открытии она опять скрыта.
Редактор заменяет список в панели; удаление меняет только кнопки карточки.
Общего ScrollViewer нет; прокрутка только списка и текста. Экспорт диагностики
(NotesEnabled=False) сохраняет ширину 352, автоматическую высоту и отсутствие счётчиков.
`Ask.UI.UnitTests/Services/Calendar/TaskTitleTests.cs` проверяет реальное bitmap-зачёркивание многострочного заголовка, снятие отметки и отсутствие анимации при начальной загрузке выполненной записи.

Хранилище проверяется `Ask.UI.UnitTests/Services/Calendar/CalendarNoteServiceTests.cs`:
CRUD/перенос даты, сохранение между экземплярами, валидация, повреждённый файл и
параллельные записи.

`ExecutionIndicatorSurface` — некликабельная плашка 32×32 с иконкой
`Ask.UI/Shared/Components/Icons/UploadErrorIcon` размером 18 и рабочей подсказкой на Border.
Несмотря на историческое имя UploadErrorIndicator, это индикатор выполнения:
`SystemStateEvents.LockedChanged → StateEventsBinder.OnLockedChanged` показывает/скрывает
иконку; Visibility плашки связана с Visibility иконки. `ApplyExecutionIndicatorColor`
назначает NotificationSuccessIconBrush для Idle и NotificationErrorIconBrush для Real,
а также поясняющую подсказку; OnIdleModeChange обновляет режим. Пульсация 1↔0.55
с SineEase запускается через IsVisibleChanged → Storyboard.Begin и удаляется при скрытии /
Unloaded → Storyboard.Remove; анимация скрытого индикатора не продолжает работать.
Переключение темы вызывается через `Button.Click → MainWindow.ThemeToggleButton_Click`
после отпускания, чтобы состояние Pressed было видно до смены темы.
Пункты напрямую связываются с дочерними ViewModel из `MainWindowViewModel`;
`UiEventsBinder` изменяет видимость контекстных файловых команд и передаёт меню
в `MenuHotkeyBinder.BindAutoRenumbering`.

Верхняя панель делит доступную ширину между меню (`*`) и блоком пользователя,
темы и оконных кнопок (`Auto`). `Menu.ItemsPanel` использует горизонтальный
`WrapPanel`: при нехватке места существующие пункты переносятся на следующие
строки, а высота строки shell увеличивается автоматически. Механизм работает
от фактического WPF layout и DPI-независимых единиц, не проверяет разрешение или
ширину окна и не создаёт вторую версию меню. `WindowService` управляет только
состоянием окна; адаптация меню не проходит через ViewModel или обработчик
`SizeChanged`. Размер блока пользователя, темы и оконных кнопок привязан к
высоте одного пункта `File`, а не к суммарной высоте `mainMenu`; это исключает
цикл обратной связи «перенос меню → увеличение кнопок → уменьшение места меню».

Ключевые файлы: `MainWindow/MainWindow.xaml`,
`MainWindow/ViewModels/MainWindowViewModel.cs`,
`MainWindow/Events/UiEventsBinder.cs`,
`MainWindow/HotkeyBindings/MenuHotkeyBinder.cs`,
`MainWindow/Services/WindowService.cs`,
`MainWindow/Engine/AppServices.cs`.

`UI.Components.MultiEditorControl` is the main workspace. It exposes:

- `IEditorDocumentService` → `UI.Services.FileManager.FileService`;
- `IRunService` → `RunControlService`;
- `IProtocolViewerService` → `UI.Services.ProtocolManager.ProtocolService`;
- `IWorkspaceService` → `ControlManager`;
- `ITranslationService` → `UI.Services.TranslationService`.

`MainWindow.Services.MultiWindowService` is the shell adapter over these contracts.
`FileManager` and `EditorWorkspaceModel` own containers, dock items, open paths and
user controls. `TextEditorUI` wraps AvalonEdit; `TranslatorItem` holds source and
formatted editors; `RunControl` hosts ProtocolUI, translated source and error list.
Оба `TextEditorUI` подключают общий `LiveDiagnosticsController` из `Ask.UI`.
В редактируемых исходниках он рисует красные волнистые подчёркивания ошибок
и жёлтые (`Gold`) предупреждений с описаниями при наведении. Отдельный renderer
не использует коллекцию маркеров поиска/исполнения. При изменении текста или
документа и при `Unloaded` старые диапазоны сразу очищаются и запрос отменяется;
устаревший результат не применяется. При повторной загрузке проверяется новый снимок.
Read-only документы, OPK/OPKW и протоколы не анализируются. Ошибка фоновой проверки
показывается предупреждением о незавершённом анализе; следующий edit запускает проверку заново.
`Diagnostics/DiagnosticSnapshot.cs` строит индексы диапазонов в фоне с проверками отмены:
совпадающие диапазоны хранят сообщения вместе, перекрывающиеся/смежные диапазоны
объединяются отдельно для отрисовки ошибок и предупреждений. Сообщения не обрезаются.
Снимок также хранит отсортированные позиции для навигации: `F8` выбирает и прокручивает
к следующей видимой диагностике, `Shift+F8` — к предыдущей; на границах списка переход
циклический. Режим «Всё» включает в обход ошибки и предупреждения, «Только ошибки» — ошибки.
UI публикует готовый снимок заменой ссылки; переключение видимости ошибок/предупреждений
не фильтрует и не перестраивает весь индекс. При отключении обоих видов подчёркивания
анализ отменяется и новые проверки не запускаются до включения настройки.
Renderer выбирает индексированные диапазоны видимой области и кэширует две frozen
`StreamGeometry` (по одной на severity); при наложении красная линия рисуется последней.
`VisualLinesChanged`, прокрутка, resize, смена снимка/видимости сбрасывают геометрию.
При `MouseHover` контроллер проверяет реальные прямоугольники подчёркнутых
фрагментов через `DiagnosticUnderlineRenderer.GetDiagnosticsAt(Point, out Rect)`:
это учитывает последний символ, переносы строк и прокрутку без округления к позиции каретки.
Поиск ограничен visual line под указателем, прямоугольники фрагментов кэшируются до
изменения layout; над теми же группами возвращается прежний список сообщений.
`Diagnostics/DiagnosticHoverPopup.cs` показывает рядом с фрагментом отдельный WPF `Popup`
с заголовком «Ошибка»/«Предупреждение», цветной полосой и полным описанием;
пересекающиеся сообщения отображаются вместе, ошибки первыми. Карточка использует
`ToolTipBackgroundBrush/ToolTipForegroundBrush/ToolTipBorderBrush` текущей темы,
перенос текста и виртуализированный `ListBox` с recycling: WPF создаёт элементы только
для видимой части списка, все сообщения доступны при прокрутке. Шаблон сообщения —
`Diagnostics/DiagnosticHoverResources.xaml`; карточка не зависит от глобального шаблона `ToolTip`.
`MouseMove` сохраняет карточку над тем же фрагментом; задержка закрытия 180 мс
позволяет перевести курсор на саму карточку. Она закрывается при уходе с обеих областей,
редактировании, смене документа, прокрутке/изменении размера редактора, клике в редакторе/нажатии клавиши,
деактивации/перемещении окна и `Unloaded`. Подписки на окно снимаются при `Unloaded`.
`VisualLinesChanged` не закрывает карточку: создание Popup само может вызывать перерасчёт layout.
### Document saving and close confirmation

Единый признак несохранённых изменений строится по содержимому, а не по факту события
`TextChanged`. `TextEditorService.CreateTextEditor` и `FileCreateService` фиксируют
исходный `TextEditorModel.SavedTextSnapshot`; `DocumentTextState.IsModified` сравнивает
его с текущим текстом после удаления начального BOM и нормализации `CRLF`/`CR` в `LF`.
Поэтому открытие, переключение вкладок, UI-redraw и техническое представление переводов
строк не делают документ изменённым. Штатные Undo/Redo AvalonEdit меняют текущий текст:
возврат точно к снимку автоматически снимает modified-state, Redo снова его устанавливает.
Если снимка нет, `FileCompareService` читает файл с `TextEditorModel.Encoding` и применяет
то же сравнение; отсутствие файла считается изменением.

Индикация:
`TextEditorUI.TextChanged → DockItemService.UpdateModifiedIndicator
→ FileCompareService.HasFileChanged → DocumentTextState.IsModified
→ DockItem.TabText = Title + " *" / Title`. `DockItem.Title` не меняется и остаётся
ключом `EditorWorkspaceModel.FilePaths`.

Обычное сохранение:
`FileViewModel.SaveFileCommand → MainWindow.Services.FileService.SaveFileAsync
→ MultiWindowService.EditorDocumentService.SaveFile
→ UI.Services.FileManager.FileService.SaveFile
→ SaveFileManager.SaveFile(active DockItem)
→ FileCompareService.HasFileChanged`; неизменённый документ не записывается.
Изменённый документ проходит `SaveDataFromTextEditor
→ WriteTextFileAtomically(temp рядом с целью, кодировка TextEditorModel.Encoding,
опциональное шифрование протокола, File.Replace/File.Move)
→ DocumentTextState.MarkSaved → UpdateModifiedIndicator`.
Снимок меняется только после успешной замены целевого файла; ошибка записи оставляет
прежний файл и modified-state. UTF-8 BOM/no-BOM и CP866 сохраняются выбранным экземпляром
`Encoding`, полученным при автоопределении в `EncodingService` или смене кодировки UI.
`SaveFileAs` после успешной записи дополнительно меняет `FilePath`, `FileName`, заголовок
и словарь путей. Резервная копия при выборе «Нет» также пишется атомарно, UTF-8 без BOM.

Закрытие одной вкладки имеет единственную точку подтверждения:
`DocumentTab/Ctrl+F4/ControlManager → DockItem.PerformClose
→ DockItem.Closing (подписка DockItemService.ConfigureDockItemClosing)
→ SaveFileManager.ConfirmClose → FileCompareService.HasFileChanged
→ Yes: SaveFile / No: SaveBackup / Cancel: e.Cancel=true`.
`ControlManager` не выполняет предварительный `ConfirmClose`, поэтому один и тот же
несохранённый буфер больше не запрашивается повторно. Закрытие контейнера вызывает
`PerformClose` для каждого его DockItem и прекращается на первом Cancel/ошибке записи.

Передача исходника в транслятор является перемещением того же редактора, а не закрытием
документа: `TranslationServices.TryCreateNewTranslator
→ MultiWindowService.RemoveActiveTextEditor(isTranslation: true)
→ TextEditorService.CloseActiveTextEditor
→ DockItemService.CloseForTransfer → DockItem.PerformClose`. На время этого вызова
`DockItemService` подавляет только close-confirmation данного DockItem; буфер и его
`SavedTextSnapshot` переходят в `TranslatorItem` без записи в основной файл или Backup.
`TranslationInputNormalizer.Normalize` создаёт отдельный нормализованный вход транслятора
(служебные символы, мнемоники, табуляция/отступы), не присваивая его `TextEditorUI.Text`.
Исходник меняется только при явном согласии пользователя заменить латинские символы;
`TranslatorItem.TranslatedSourceText` хранит фактический текст исходного редактора,
поэтому техническая нормализация не создаёт ложный признак устаревшей трансляции.

Завершение приложения:
`Window/File Exit → MainWindow.Close → Window.ClosingCommand
→ WindowService.HandleWindowClosingAsync
→ IEditorDocumentService.ConfirmCloseAll
→ UI FileService → SaveFileManager.ConfirmCloseAll`.
Менеджер разворачивает `TextEditorContainer.DockItems`, для `RunControl` берёт
`SourceDocument`, дедуплицирует документы по экземпляру исходного `TextEditorUI` и
вызывает `ConfirmClose` не более одного раза на документ. Cancel или ошибка сохранения
устанавливает `CancelEventArgs.Cancel` и оставляет приложение и буферы открытыми.

Ключевые файлы: `UI/Services/FileManager/DocumentTextState.cs`,
`UI/Services/FileManager/FileCompareService.cs`,
`UI/Components/MultiEditorMethods/SaveFileManager.cs`,
`UI/Services/DockItemService.cs`, `UI/Services/TranslationInputNormalizer.cs`,
`UI/Components/MultiEditorMethods/ControlManager.cs`,
`Ask.Core/Shared/Metadata/View/EditorHost/IEditorDocumentService.cs`,
`MainWindow/Services/WindowService.cs`, `MainWindow/Services/TranslationServices.cs`.

Панель действий итогового протокола находится внутри его вкладки. Для пары
«исходная/транслированная программа» общие действия открытия, перехода к папке и
печати находятся в панели исходника рядом с сохранением и трансляцией; отдельной
внешней панели над транслированным представлением нет. Для состояния оборудования
панель действий отсутствует.

### Runner docking layout

Текущий production-путь: `UI/Controls/Runner/RunControl.xaml` содержит
`ExecutionWorkspaceControl` на AvalonDock. Шесть панелей (протокол, ошибки,
оборудование, транслированная программа, исходник и итоговый протокол) размещаются,
объединяются и выносятся в floating windows через AvalonDock. Прежние `DockItem`
сохраняются только как оболочки содержимого и панелей действий; они больше не входят
во внутренний `DockControl` исполнителя.

Call chain: `RunControl` constructor → `InitializeWorkspaceDocuments`
→ `ExecutionWorkspaceControl.SetContent` → `InitializeDocking` → `Loaded`
→ `InitializeDockLayout` → `RestoreRunnerLayout`. `SetLeftEditor` создаёт оболочки
`TranslatorEditor`/`DevicesStatus`, а `ShowRunnerDocument` сопоставляет их с
`ExecutionWorkspacePane` и вызывает `SetContent`/`SetTitle`/`ShowPane`.
`SourceDocument` и итоговый протокол подключаются тем же путём. Выбор при старте и
переходе из ошибок: `SelectRunnerDocument → ActivatePane`.

`RunControl.LayoutPersistence.cs` через `RunnerWorkspaceLayoutPersistence` хранит
раскладку в `Resources/app.db`, таблица `UiLayouts`, ключ `("runner", роль)`.
Если записи ещё нет, импортируется читаемый `<role>.avalondock.json` из
`%LocalAppData%/AskMkiM/runner-layout` вместе с `.display.xml`, если он есть.
Старые файлы остаются на месте и не обновляются.
`JsonLayoutSerializer` хранит геометрию, вкладки и floating windows; содержимое
повторно связывается по постоянным `ContentId`. Повреждённая/неполная раскладка
заменяется исходной. При закрытии внешнего `DockItem`, содержащего `RunControl`,
раскладка сохраняется, floating windows закрываются, подписки снимаются, а поздние
показы блокирует `_closingDockLayout`.
При fixup пустые панели (в частности ещё не сформированный итоговый протокол)
временно получают sentinel-content: штатный AvalonDock иначе удаляет unresolved
`LayoutAnchorable`, после чего вся сохранённая раскладка ошибочно считалась неполной.
После индексации sentinel снимается, а скрытое состояние панели сохраняется.

`FloatingWindowPlacementStore` сериализует координаты и размеры каждого floating
window в долях рабочей области его монитора. XML сохраняется вместе с JSON одной
записью SQLite. При
восстановлении монитор ищется по системному имени; если он недоступен, используется
монитор окна приложения. Относительная геометрия пересчитывается под текущую рабочую
область и DPI, ограничивается её границами и минимальным размером. Поэтому раскладка
одной роли сохраняет пропорции при переходе между мониторами разного размера и
масштаба. Отсутствующий или повреждённый XML не отменяет основную
AvalonDock-раскладку.

`RunnerSourceStyle` содержит общую панель исходника: открыть, показать в папке,
напечатать, сохранить и транслировать. Первые три действия через
`ResolveActionDocument` направляются к связанному `TranslatorEditor`.
`RunnerTranslationStyle` показывает транслированную программу без дублирующей
внешней панели. `RunnerDocumentStyle` сохраняет отдельные действия итогового
протокола, включая экспорт PDF. Изменение `DockItem.TabText` синхронизируется с
заголовком AvalonDock через `DependencyPropertyDescriptor`.
Сброс раскладки находится в `Настройки → Интерфейс`:
`UiSettingsControl.ResetRunnerLayoutButton_Click` → подтверждение
→ `RunnerWorkspaceLayoutPersistence.Reset` сохраняет запись без данных раскладки
для текущей роли → `ExecutionEvents.RunnerLayoutResetRequested(RoleType)`.
Активные `RunControl` этой роли возвращаются к стандартной раскладке и повторно
связывают документы. Если исполнитель не открыт, стандартная раскладка применяется
при следующем открытии. Наличие записи после сброса исключает повторный импорт
старых файлов.
Высотой панели ошибок управляет AvalonDock; `RunControl` не подписывается на
`ErrorListControl.DesiredHeightChanged`, чтобы не создавать цикл
`RefreshCurrentPage → DesiredHeightChanged → RefreshLayoutFromHost`.

### Настройки по ролям

`RoleSettings` в `Resources/app.db` содержит разделы `interface`, `protocol`, `execution`,
`device-display` и `hotkeys`. При инициализации недостающие профили копируют прежние
значения из общих таблиц без перезаписи существующих профилей. При входе загружается
профиль роли, при переключении также перевязываются горячие клавиши.
`RoleSettings` и `UiLayouts` зарегистрированы в `AppDbContext` и доступны для
чтения в окне «База данных» без редактирования сериализованных значений.
Раскладки исполнителя (`UiLayouts`), архива и высота списка ошибок раздельные;
история файлов не переносится из старого общего файла в другие роли.
Таблицы приборов, калибровки и задержки не меняются. Холостой режим, аппаратная
симуляция, проверка питания и совместимость с АСК-МКИ остаются настройками стенда.

#### Historical custom docking implementation (до AvalonDock)

Следующее описание относится к предыдущей реализации и оставлено для навигации по
собственной библиотеке `UI/Windows/WpfDocking`, которая всё ещё используется внешним
workspace приложения, но больше не управляет внутренними панелями `RunControl`.
`DockPaneManager.Focus` запускает вложенный Dispatcher frame только для
`DockPosition.Floating`: обычные document-вкладки (включая внешний `RunControl`)
не ожидают создание нативного floating window и не могут зависнуть в `DoEvents`.
Ранее `UI/Controls/Runner/RunControl.xaml` содержал один `RunnerDockManager`.
`ProtocolPane` содержал `MainContent` с ProtocolUI,
`ErrorsPane` — `ErrorListBoxVertical`. Транслированная программа, состояние
оборудования, исходник и итоговый протокол создаются отдельными DockItem в этом же
DockControl. Вложенный ChildTextEditorContainer и общий DocumentsPane удалены.
Каждую вкладку можно объединить с протоколом/ошибками, расположить рядом с ними
или вынести в floating window. DockItem.Content сохраняет исходные типы
TranslatorEditor, DevicesStatus и ResultProtocolEditor.

`RunControl` constructor → InitializeDocking → Loaded → InitializeDockLayout
в `UI/Controls/Runner/RunControl.Docking.cs`. Начальная раскладка создаётся один раз:
ProtocolPane.Show(Document) → ErrorsPane.Show(protocol.FirstPane, Dock.Bottom,
savedHeight). ShowRunnerDocument размещает первый документ справа от левой
области протокола/ошибок, остальные — вкладками рядом с существующим документом.
Повторный Loaded сохраняет пользовательскую раскладку.

RunControl.LayoutPersistence.cs сохраняет раскладку отдельно для учётной записи
RoleAuthorizationConfig.CurrentRole, зафиксированной при создании исполнителя.
RunnerLayoutStore хранит JSON в LocalAppData/AskMkiM/runner-layout/<role>.json.
Закрытие вкладки или окна и CaptureWorkspaceSession сохраняют раскладку до
удаления DockItems. DockLayoutAdapter.Save формирует порядок и действия размещения,
исполнитель переводит фиксированные размеры видимых SplitContainer в веса Star
по фактическим размерам детей и сохраняет уже заданные веса даже при временном
ограничении размера окна. RestoreRunnerLayout сопоставляет постоянные ключи панелей с новыми
DockItems и вызывает DockControl.Load. При ошибке используется исходная раскладка.
Сторона действия ShowAsSidePaneAction определяется положением добавляемой панели
в дереве, а IsSizeForTarget отдельно указывает, к какой стороне относится размер.
RunnerLayoutStore мигрирует старые JSON без версии, где эти признаки были смешаны.
Плавающие прямоугольники ограничиваются рабочей областью доступного монитора.
При смене учётной записи RestoreWorkspaceSession скрывает плавающие документы
уходящей сессии и показывает их при её повторном подключении.
Итоговый протокол сохраняет свою панель в скрытом виде между запусками и
заполняется новым текстом при поступлении результата. Содержимое документов в
файл раскладки не записывается. Регрессия проверяется режимом runner-layout
стенда tools/DockingFreezeRepro с временными файлами настроек.
При первоначальном показе выбранной остаётся транслированная программа:
SourceDocument добавляется с DockItemShowMethod.Deselect. StartTest выбирает
вкладку TranslatorEditor через SelectRunnerDocument при начале каждого запуска.
Если DockPosition ещё Unknown и RunnerDockManager не загружен, выбор выполняет
штатный ShowDocuments на Loaded; Show(Select) для такой вкладки не вызывается.
Выбор не размещает Unknown-документ даже во время инициализации загруженной
области: это делает ShowDocuments. Размещённая вкладка выбирается через Show(Select).
Инициализация завершается после создания обеих базовых панелей.
Итоговый протокол, полученный до готовности раскладки, показывается после Loaded;
очистка или замена до показа отменяет предыдущий результат.
ApplySourceTranslation использует тот же путь выбора обновлённого документа;
во время выполнения пользователь может переключать вкладки самостоятельно.

SetLeftEditor закрывает только предыдущие документы, сохраняя ProtocolPane и
ErrorsPane и SourceDocument. Отложенный обработчик DockControl.Loaded отписывается при первом
вызове и проверяет наличие текущих DockItem, поэтому замена программы до Loaded
и повторная загрузка не возвращают старые вкладки. ShowInspectionProtocol
также использует ShowRunnerDocument. Открытие, PDF, печать и возврат к исходнику
сохраняют прежние обработчики. `RunnerDocumentStyle` в RunControl.xaml задаёт
DockItem.ControlTemplate с отдельной DocumentActionPanel над ContentPresenter.
Стиль назначается только транслированной программе и итоговому протоколу, сохраняя
исходный DockItem.Content. Текст шапки привязан к TabText конкретного DockItem,
кнопки передают этот DockItem через Tag → GetActionDocument(sender), поэтому
действие относится к документу своей панели независимо от фокуса в другой области.
DockItem.Tag=FileType.InspectionProtocol включает кнопку экспорта PDF только
в итоговом протоколе. Панель перемещается и выносится вместе со своей вкладкой.

Фокус документов больше не перенаправляется в ProtocolUI через прежний LeftBox.
Режим read-only транслированного редактора задаётся в UI.Services.TranslationService.
Обработчики точек остановки находят редактор через GetTranslatorEditor независимо
от выбранной вкладки. Переход из ошибок/точек остановки активирует нужный DockItem.

DocumentTab.HideCloseButton=True, HideOnPerformClose=False и RunnerPane_Closing
предотвращают закрытие двух обязательных панелей. Документы сохраняют прежнюю
политику скрытия кнопок закрытия.

Вместо BottomRow/GridSplitter используется `DockPaneSplit`. Событие
`RunnerDockManager.DockItemStateChanged` обновляет подписку на SplitterDistance
актуального вертикального split таблицы ошибок. Изменение размера запускает
DispatcherTimer 250 мс → `ErrorListLayoutSettings.SaveHeight` и
`ErrorListBoxVertical.RefreshLayoutFromHost`. `DesiredHeightChanged` меняет размер
только самостоятельной вертикальной панели, когда SplitterDistance относится
к ней и пользовательское изменение размера не ожидает завершения. Объединённые
вкладки и горизонтальная компоновка автоматически по высоте не перестраиваются.
После ручного изменения SplitterDistance `_errorHeightCustomized` сохраняет
выбранную пользователем высоту до закрытия экземпляра исполнителя.
Unloaded останавливает timer и снимает DependencyPropertyDescriptor-подписку.

Loaded также находит внешний DockItem с `Content == RunControl` и подписывается
на StateChanged. `Close → RunnerOwner_StateChanged` разрешает внутреннее закрытие,
закрывает все DockItems единого RunnerDockManager и снимает подписки.
Floating windows документов и панелей закрываются вместе с исполнителем.
При окончательном закрытии RunControl отписывается от событий состояния, устройств,
просмотра протокола и точек останова. TranslatorItem подписывается на точки останова
на Loaded и отписывается на Unloaded. EventAggregator снимает снимок подписчиков
под блокировкой списка и вызывает обработчики вне неё.
Серия изменений docking объединяется в одно обновление таблицы ошибок через Dispatcher;
закрытие и выгрузка отменяют отложенное обновление. Сохранение пропорций обходит
визуальные панели только при наличии фиксированного разделителя и только в окнах этого исполнителя.
NativeFloatingWindow направляет системную команду пользователя SC_CLOSE в
FloatingWindow.PerformClose, где действуют правила закрытия вкладок.
Прямой WM_CLOSE от Application.DoShutdown обрабатывает WPF, поэтому защищённая
плавающая панель не удерживает процесс. Регрессия проверяется режимом shutdown-floating.
При начале drag `DockManager.WindowHandler` обходит только те `NativeFloatingWindow`,
которые ещё подключены к `PresentationSource`. Переходная модель с `IsVisible == true`
и уже отсоединённым visual пропускается в инициализации координат и hit testing,
поэтому `PointFromScreen` не падает. Регрессия проверяется режимом `stale-floating`.
После Close флаг _closingDockLayout запрещает InitializeDockLayout,
ShowRunnerDocument и ShowInspectionProtocol: позднее завершение протокола
не создаёт новые панели и не обращается к уже удалённому ProtocolPane.FirstPane.
ApplySourceTranslation игнорирует результат для закрытого исполнителя;
PrepareSourceForRunAsync и TranslateCurrentSourceAsync отклоняют запуск/трансляцию,
а результат асинхронной трансляции повторно проверяется после await.
Отменённое Closing не запускает очистку. Это также устраняет описанный в
историческом расследовании orphan-window сценарий для такого владельца RunControl.

### AvalonDock execution workspace

`Ask.UI/ThirdParty/AvalonDock/Integration/ExecutionWorkspace/ExecutionWorkspaceControl.xaml(.cs)` —
production-оболочка docking-области исполнителя на AvalonDock 5.0.1. Она не зависит
от execution logic; `UI.Controls.Runner.RunControl` передаёт готовое содержимое и
управляет его жизненным циклом.

Компонент программно создаёт шесть независимых `LayoutAnchorable` с постоянными
`ContentId`: протокол, ошибки, состояние оборудования, транслированная программа,
исходная программа и итоговый протокол. Все панели запрещено закрывать и скрывать,
но разрешено перемещать, объединять во вкладки, стыковать как документы и выносить
в floating windows. `SetContent(ExecutionWorkspacePane, object)` связывает существующий
production-контрол с панелью без зависимости AvalonDock от execution logic;
`ActivatePane` отвечает только за выбор вкладки.

`SaveLayout` атомарно сохраняет JSON через `JsonLayoutSerializer` во временный файл
и затем заменяет целевой. `TryRestoreLayout` сопоставляет содержимое по `ContentId`;
неполная или повреждённая раскладка отклоняется с возвратом к исходной. `ResetLayout`
создаёт начальную схему: протокол над ошибками слева, четыре документные вкладки справа.
`ThemeSettings.CurrentTheme/ThemeChanged` переключает `ArcDarkTheme`/`ArcLightTheme`;
подписка действует только между `Loaded` и `Unloaded`. Фон контейнера берётся из
тематического ресурса AskMkiM `SettingsNestedGroupBackgroundSolidColorBrush`.

Исходники официального релиза зафиксированы в `Ask.UI/ThirdParty/AvalonDock/source/`
по Ms-PL; `Ask.UI/ThirdParty/AvalonDock/source/Directory.Build.props` локально собирает WPF-проекты для
`net8.0-windows`, поскольку официальный NuGet 5.0.1 не содержит этой target framework.
`Ask.UI/ThirdParty/AvalonDock/source/Directory.Build.targets` отключает strong-name
для локально поставляемых сборок, чтобы ALINK не подписывал satellite resources в Visual Studio.
`Ask.UI/Ask.UI.csproj` исключает upstream-дерево из собственных default items и
ссылается на `AvalonDock`, `AvalonDock.Serializer.Json` и `AvalonDock.Themes.Arc`
как на source projects. Собственный integration-код и стили лежат рядом, но вне
`source`, чтобы обновление upstream не смешивалось с кодом AskMkiM.
Интерактивный изолированный стенд —
`tools/ExecutionWorkspacePrototype/`; регрессии JSON и повреждённой раскладки —
`Ask.UI.UnitTests/Controls/ExecutionWorkspace/ExecutionWorkspaceControlTests.cs`.

### Runner source editing

`MainWindow/Services/TranslationServices.RunAsync` получает живой исходный
`TextEditorUI` из левой стороны `TranslatorItem` до удаления транслятора.
`PrepareRun → RunControl.SetLeftEditor(translation) → SetSourceEditor(source)`
переносит оба редактора в исполнитель. `RunControl.Source.cs` хранит
`SourceDocument` с исходным `TextEditorUI`, моделью, кодировкой, SavedTextSnapshot
и текущим текстом, отсоединяет старого визуального владельца. `RunnerSourceStyle`
содержит собственные кнопки сохранения и трансляции. Исходник остаётся редактируемым;
результат трансляции и итоговый протокол остаются только для чтения. SourceDocument
показывается в панели AvalonDock через `ShowRunnerDocument`.

Сохранение: `SaveSourceButton_Click → SaveSourceFile` (delegate настраивает
`DockItemService.ConfigureDockItemClosing`) → `SaveFileManager.SaveFile(SourceDocument)`
→ путь TextEditorModel/FilePaths → SaveDataFromTextEditor → штатная кодировка,
SavedTextSnapshot, UpdateModifiedIndicator. SaveFile/SaveFileAs внешнего RunControl
также перенаправляются на SourceDocument. TextChanged обновляет звёздочку исходника;
при закрытии подписка снимается. Обычное закрытие внешнего DockItem проверяет
ConfirmClose(SourceDocument): Yes сохраняет, No создаёт штатную резервную копию,
Cancel отменяет закрытие. ControlManager учитывает результат закрытия исполнителя,
включая закрытие всего контейнера, до удаления его UI.

Повторная трансляция: кнопка с существующим ExecutionPlayCircleIcon (молоточек)
→ TranslateCurrentSourceAsync проверяет глобальный ExecutionRunGuard, запрещает
повторный вход и временно отключает исполнитель → delegate TranslateSourceAsync,
назначенный PrepareRun → TranslationServices.TranslateRunnerSourceAsync.
Создаётся независимый редактор текущего текста с кодировкой, архивом и SavedTextSnapshot
→ TryPrepareTextForTranslation → RunWithTranslationProgressAsync → BuildTranslationAsync
→ CommandTranslationManager.BuildTranslation/SetSourseLines в Task.Run.
При отсутствии ошибок создаётся read-only редактор результата, заполняются SourceLines,
разрешённые строки и номера команд; RestoreBreakpoints сохраняет точки по номерам команд
→ RunControl.ApplySourceTranslation заменяет редактор внутри существующего TranslatorEditor,
обновляет TranslationModels и исполняемый ControlProgram, синхронизирует точки и выбирает
вкладку результата. Панели, раскладка и итоговый протокол не пересоздаются.
При ошибках вызывается CreateNewTranslator с preparedResult: повторной трансляции нет,
открывается штатный TranslatorItem с диагностикой, исполнитель закрывается.
Исключение/отмена подготовки не обновляют последний успешный результат.
Запись на диск не требуется. OnLockedChanged отключает кнопку через SourceDocument.Tag.
IsTransferringSource пропускает запрос сохранения при передаче текста.
Отложенная очистка закрытого исполнителя в DockItemService сохраняет состояние
активной программы при таком переходе, не отключая только что открытый транслятор.
`UI/Services/TranslationService.AddTranslatorItem` сначала успешно создаёт
TranslatorItem, затем закрывает контейнер исполнителя, включая floating-панели.
До этого исходный редактор остаётся в исполнителе; при ошибке нового сценария
CreateNewTranslator не открывает дисковую версию поверх несохранённого текста.
Повторный запуск без трансляции получает прежний результат через
`GetRunEditor → RunControl.GetTranslatedEditor` и переносит SourceEditor в новый
RunControl без сохранения и потери правок. Выполняются прежние TranslationModels;
правки исходника вступают в выполнение после новой трансляции.
RunAsync отклоняет замену исполнителя при активном выполнении или передаче исходника.
PrepareSourceForRunAsync отклоняет запуск во время трансляции до показа YesNo.
Меню «Выполнение» и горячие клавиши используют CanExecute команд TranslationViewModel.
TranslationServices проверяет активную вкладку и формат исходной программы;
фоновый редактор не участвует. В архиве на проверке доступен только выбранный файл
со статусом OK. В основном архиве доступен только «Запуск»: меню и кнопка
предпросмотра передают выбранный файл в один путь запуска без перехода через хоткей.
У активного исполнителя доступен повторный запуск, но не трансляция
из общего меню. Недоступные пункты показывают замок вместо сочетания клавиш.

Снимок последнего транслированного текста хранится отдельно от SavedTextSnapshot:
CreateNewTranslator/EditExistingTranslator устанавливают TranslatorItem.TranslatedSourceText;
RunAsync переносит его в RunControl.TranslatedSourceText (включая повторный запуск).
ApplySourceTranslation обновляет снимок только после успешной трансляции.
ProtocolUI.BeforeStartAsync → RunControl.PrepareSourceForRunAsync вызывается под
защитой _isStartPending, до проверки питания, захвата execution guard и очистки протокола.
При отличии исходника от снимка показывается YesNo: No запускает прежние модели,
Yes вызывает TranslateCurrentSourceAsync и продолжает запуск только при успехе;
ошибки открывают транслятор и возвращают false. Проверка действует для кнопки,
горячих клавиш и StartAsync. Сохранение файла не снимает признак устаревшей трансляции.

Проверка без оборудования: режим `source-editor` в `tools/DockingFreezeRepro`
проверяет шесть вкладок, размещение исходника рядом с протоколом, обе темы,
сохранение и snapshot, dirty indicator, Yes/No, обновление на месте, запрет трансляции при занятом guard,
передачу несохранённого буфера через штатный UI TranslationService и закрытие панелей.
Режим inline-translation с путём к отдельно собранному AskMkiM.dll проверяет
фактический TranslateRunnerSourceAsync: обновление моделей и редактора, сохранение
отключённых точек останова и открытие диагностического транслятора при ошибках.
Требует свежего изолированного каталога стенда, где создаётся пустая тестовая БД.

### Docking layout measurement

`UI/Windows/WpfDocking/Windows/SplitContainer.cs` обслуживает раскладку всех
DockPaneSplit/DockTreeSplit и вложенных docking-контейнеров. Runtime-цепочка
`WPF layout → SplitContainer.MeasureOverride → GetRects → CalculateLengthes →
Child.Measure(выделенная область)` вычисляет пиксельные и пропорциональные размеры.
При конечных размерах родителя и заданном Pixel/Star расстоянии дочерние элементы
измеряются сразу в своей области. Предварительное natural-size измерение нужно
для AutoPixel/AutoStar только со стороны IsSplitterTopLeft, определяющей размер;
поперечная ось ограничена доступной шириной/высотой. Если родитель передал
бесконечность по одной из осей, естественные размеры измеряются для обеих сторон.
`ArrangeOverride → GetRects` использует тот же расчёт для размещения и разделителя.

Ранее оба Child на каждом проходе сначала измерялись с бесконечностью по обеим
осям. Во вложенных контейнерах это умножало количество измерений и раскладывало
невидимые строки ProtocolListBoxUI, включая TextBox/TextBlock форматирование.
Дампы зависшего процесса 5 ноября 2026 подтвердили нагрузку UI-потока в этом пути.
Изолированный сценарий с 200 сообщениями и четырьмя SplitContainer воспроизводил
задержку более 30 секунд на прежней UI.dll; исправленная версия сохраняет
виртуализацию строк и проходит обновления до DispatcherPriority.ApplicationIdle.

Регрессия размеров, Auto-режимов, неограниченного родителя и вложенных измерений
находится в `Ask.UI.UnitTests/Controls/Docking/SplitContainerMeasureTests.cs`.
`tools/DockingFreezeRepro` в режиме `protocol-layout` использует настоящий
`Ask.UI.Components.ProtocolListBox.ProtocolListBoxUI`, добавляет 200 строк и
15 обновлений, проверяет число созданных ListBoxItem и завершение layout.
Watchdog через 30 секунд завершает только процесс стенда с кодом 2 при зависании.

Открытый `.asktrace` отображается через `SavedExecutionProtocolUI` и
`ProtocolListBoxUI`; рядом с его штатной вертикальной прокруткой размещается
`ErrorOverviewBar`. Полоса получает строки из существующей коллекции
`ShowMessageModel`: `Status.Error` или `ExecutionError`; для строк `Info`/`null`
распознаются новая метка оборудования `[ERR]` и legacy-метка `[БРАК]`.
`AppendLineAsync → AddOverviewDiagnostic`
индексирует только новое сообщение; `RefreshErrorOverview` пересоздаёт индекс после загрузки/удаления.
`DisplayItems_CollectionChanged` дополняет `_visibleIndices` при добавлении в конец
уже построенного индекса. Вставка, удаление, перенос, замена и Reset помечают индекс
для полного пересчёта в RefreshOverviewPositions. Обычный поток добавления сохраняет
индекс за O(1) на строку вместо повторного обхода всей коллекции. Регрессии привязок
скрытых/раскрытых логов и индекса находятся в
`Ask.UI.UnitTests/Components/ProtocolListBox/ProtocolRenderingOptimizationTests.cs`.
`RequestOverviewUpdate` откладывает обновление полосы для обычных записей на один цикл
`DispatcherTimer` (100 мс); потоковое добавление команд и ошибок использует тот же пакетный
цикл, чтобы серия сообщений не перестраивала геометрию карты несколько раз за кадр.
После загрузки, удаления и очистки `RefreshErrorOverview` выполняет обновление сразу.
Прокрутка обновляет только видимую область, без повторной классификации сообщений;
изменения scrollbar и viewport объединяются `RequestScrollMetricsUpdate` в один проход
`DispatcherPriority.Render`.
`RefreshErrorOverviewViewport` задаёт видимый диапазон через `VerticalOffset/ExtentHeight`
и `(VerticalOffset + ViewportHeight)/ExtentHeight`; от наличия штатного ScrollBar/Thumb он не зависит.
Автопрокрутка `AppendLineAsync → RequestScrollToEnd` следует за хвостом, пока пользователь
не прокрутил список вверх. `ProtocolScrollViewer_ScrollChanged` отличает пользовательское
смещение от изменения `ExtentHeight`; удержание хвоста выполняет только отложенный
`RequestScrollToEnd`, поэтому одно добавление не запускает второй переход в конец из
`ScrollChanged`. Принудительный `InvalidateMeasure` на каждую запись не используется.
`ClearAsync` возобновляет слежение.
Синхронизация ширины верхних панелей execution/inspection с разделителем основной области
выполняется `ProtocolUI.UpdateProtocolManagerLayout` только при `SizeChanged` панелей и
`IsVisibleChanged` разделителя. Она не подписана на общий WPF `LayoutUpdated`: добавление
строки протокола не должно повторно выполнять `TranslatePoint` и менять ширины колонок.
`AppendLineAsync` применяет запись синхронно, когда вызов уже находится в UI-потоке,
не создавая отдельную Dispatcher-операцию и возможность layout-прохода между соседними
сообщениями. Для фонового потока сохраняется `DispatcherPriority.DataBind` и ожидание
фактического добавления. Шаблон использует непосредственно `ListBoxItem.ContentTemplate`
и `ContentPresenter`, без двух промежуточных `ContentControl` на каждую реализованную строку.
Прозрачный `ProtocolSelectableTextBox` сохраняет посимвольное выделение, но не создаёт
дублирующий AutomationPeer: доступный текст уже представлен видимыми TextBlock строки.
Кнопки и счётчик находятся в общей верхней строке над списком и полосой.
`RefreshOverviewPositions → ProjectOverviewOffset → ErrorOverviewBar.SetLinePositions`
проецирует маркеры в пиксельную шкалу: реализованные контейнеры дают измеренные границы,
остальные позиции интерполируются между ними и границами `ExtentHeight`.
Вне экрана геометрия остаётся оценочной из-за виртуализации; при прокрутке она уточняется.
Ошибки свёрнутой команды отображаются в позиции её заголовка.
`_visibleIndices` перестраивается при изменении `DisplayItems`, а не на каждом scroll event.
`_messageItems` сопоставляет сообщения
с визуальными элементами (включая прикреплённые ROOT-логи), `_itemGroups` — с владельцами-командами.
Кнопки справа и F8/Shift+F8 вызывают `NavigateToOverviewError → NavigateToErrorOverviewLine`
с раскрытием группы и `ScrollIntoView`; активная ошибка сохраняется ссылкой на сообщение.
Ручной переход по метке, дорожке, внешней полосе прокрутки или `MoveToLineAsync`
сбрасывает `_followTail` до изменения списка/позиции: пересчёт высоты виртуализированных
строк не должен одновременно запускать автопрокрутку в конец и вытеснять выбранную команду.
Панель показывает счётчик, активный маркер и тематические подсказки.
`GetOverviewSeverity` добавляет синие (`DodgerBlue`, `Information`)
маркеры для всех `Status.Command` — заголовков групп протокола, включая `ПИ/ПИ1`.
`IsControlProgramCommandHeader` управляет пошаговым выполнением и не фильтрует маркеры;
`CommandBlock` не отмечается. `_overviewDiagnostics` содержит команды и ошибки, `_errorOverviewDiagnostics` —
только ошибки для счётчика, стрелок и F8. Клик по команде раскрывает её и выделяет маркер.
При объединении с ошибкой кластер становится красным, но сохраняет переходы ко всем его строкам.
Клик по свободной области вызывает `ScrollToVerticalOffset` с центрированием выбранной позиции.
`ErrorOverviewBar` поддерживает предпросмотр позиции через
`ProtocolListBoxUI.GetOverviewPreview` и отдельный WPF `Popup`, но у экземпляра,
наложенного на `ProtocolVerticalScrollBar`, задано `AreToolTipsEnabled=false`.
Поэтому движение мыши, колесо и перетаскивание ползунка протокола не открывают
карточку поверх текста; навигация по маркерам и штатный ScrollBar остаются активны.
Близкие маркеры объединяются в ограниченные по высоте кластеры:
повторные клики обходят их строки, Shift+клик меняет направление. Реализация:
`Ask.UI/Controls/TextEditorControl/ErrorOverviewBar.cs`,
`Ask.UI/Components/ProtocolListBox/ProtocolListBoxUI.xaml{,.cs}`.

`ErrorOverviewBar` — `UserControl`: `ErrorOverviewBar.xaml` задаёт рамку и Popup,
`ErrorOverviewSurface.OnRender → ErrorOverviewBar.RenderOverview` рисует фон, viewport
и маркеры. `ErrorOverviewBar.Properties.cs` содержит dependency properties цветов,
геометрии, рамок, состояний, видимости категорий и подсказок; стандартные WPF
`Background/BorderBrush/BorderThickness/Padding/Opacity/Visibility` также доступны.
Изменение геометрии/фильтров → `OnAppearanceChanged → RebuildMarkers`; изменение
кистей → invalidate поверхности. Фильтры категорий проверяются в `AddMarker` до
приоритизации severity и объединения кластеров. Геометрия и mouse coordinates относятся
к внутренней поверхности, поэтому рамка и padding не смещают навигацию.
`AreToolTipsEnabled=false` закрывает Popup и исключает вызов фабрики;
`IsPositionPreviewEnabled=false` оставляет только описание маркера.
`IsNavigationEnabled` отключает клики полосы, `IsTrackNavigationEnabled` — только пустую область.
`PreviewContentTemplate` принимает строку как DataContext и заменяет содержимое карточки.
В текущем `ProtocolListBoxUI.xaml` оформление задано непосредственно на элементах:
`OverviewTrackHost.Background` не задан, `errorOverviewBar.Background` — `Transparent`, рамки отключены,
`IsViewportVisible=false` и `AreToolTipsEnabled=false`: на общем фоне протокола
видны только маркеры без всплывающего предпросмотра.
Свойства `OverviewBarStyle`, `OverviewHostStyle`, `OverviewVisibility` и
`ProtocolVerticalScrollBarVisibility` объявлены в `ProtocolListBoxUI.OverviewProperties.cs`,
но текущая разметка не привязывается к ним.
Порядок колонок: список → общая колонка обзора и `ProtocolVerticalScrollBar`.
Прозрачная полоса маркеров лежит над скроллом (`OverviewTrackHost.Panel.ZIndex=2`);
скролл центрирован и имеет `Panel.ZIndex=1`.
Локальный `ProtocolVerticalScrollBar.Margin=0` перекрывает правый отступ 5 пикселей
общего стиля `UI/Style.xaml`, чтобы центры скролла и маркеров совпадали.
Хост маркеров не рисует фон (`Background=null`) и доступен для мыши.
`errorOverviewBar.IsMarkerHitTestOnly=true → ErrorOverviewSurface.HitTestCore → IsMarkerAt`:
попадание в маркер (с учётом высоты состояния и `MarkerHitPadding`) получает полоса,
остальные позиции проходят к скроллу. Клики, Shift+клик и подсказки маркеров работают
поверх ползунка; перетаскивание скролла начинается вне маркеров.
Внутренний ScrollBar списка скрыт через `Hidden`, прокрутка и виртуализация остаются у его ScrollViewer.
`Loaded` и `ProtocolScrollViewer_ScrollChanged → RefreshVerticalScrollBar` синхронизируют
диапазон, размер Thumb, шаг страницы и позицию внешнего стандартного WPF ScrollBar;
при отсутствии прокрутки он сворачивается. `ProtocolVerticalScrollBar_Scroll`
передаёт `ScrollEventArgs.NewValue → ScrollToVerticalOffset` того же ScrollViewer.
Кнопки/F8 и счётчик протокола независимы от этих локальных настроек.
Свойства и примеры: [ErrorOverviewBar](controls/ErrorOverviewBar.md).

`Ask.UI` contains newer feature-oriented code: ProtocolNew, Archive, Notifications,
RoleManagement, ExecutionSelection and reusable controls. Оба UI-проекта пока
участвуют в runtime, но `UI` поддерживается только как legacy-интеграционный слой;
новые компоненты размещаются в `Ask.UI` согласно правилу выше.

### Валидация конфигурации устройств

Все окна настройки оборудования в `UI/Controls/Settings/DeviceConfig/` используют
общий `DeviceSettingsControl`. Поток сохранения:

```text
DeviceSettingsControl.SaveButton_PreviewMouseDown
→ DeviceSettingsControl.ValidateRequiredParameters
→ DeviceRequiredParameterValidator (тип подключения, IP и числовые поля)
→ проверка видимых общих, transport-specific и model-specific полей
→ при ошибке: подсветка секций + переход к первому полю
  + DeviceConfigNotifications.ShowRequiredParametersMissing
→ при успехе: DeviceSettingsControl.SaveEvent
→ обработчик конкретного *Window.SetSettings
→ DeviceSettingsProcessorBase.ProcessDevice
→ BaseHandler.GetConnectionDetails
→ целевой static device facade CreateAsync/UpdateAsync
→ Ask.DataBase.Engine → Ask.DataBase.Provider → SQLite
```

COM-секция делегирует создание настроек в
`Ask.UI.Components.ComSettingsComponent.CreateSettings`; её общая подсветка
управляется через `SetValidationHighlight`. `InitializeValidationTracking`
связывает редактируемые поля с секциями: изменение значения сразу снимает
подсветку соответствующей ошибки; `ComSettingsComponent.SettingsChanged`
обеспечивает тот же поток для внутренних полей COM. Проверка выполняется только
для видимых секций, выбранных текущей моделью устройства.

Ключевые файлы:
`UI/Controls/Settings/DeviceConfig/Base/BaseSettingsConfig/DeviceSettingsControl.EventHandler.cs`,
`UI/Controls/Settings/DeviceConfig/Base/BaseSettingsConfig/DeviceSettingsControl.Validation.cs`,
`UI/Controls/Settings/DeviceConfig/Base/DeviceRequiredParameterValidator.cs`,
`UI/Controls/Settings/DeviceConfig/DeviceConfigNotifications.cs`,
`Ask.UI/Components/ComSettingsComponent.xaml.cs`.

### Задержки оборудования в настройках

```text
SettingsViewModel.SettingsCommand
→ SettingsService.OpenSettings()
→ SettingsProgrammControl
→ RoleAuthorizationConfig.CurrentRole
  → Root / Administrator: DelaySettingsControl видим
  → остальные роли: DelaySettingsControl скрыт
→ AppDelays.GetSettings() для трёх числовых карточек
→ проверка Root / Administrator в SaveIcon_PreviewMouseDown
→ AppDelays.SaveAndApply(DelaySettings)
→ DelaySettingsFileService.Save() + немедленное обновление текущих DelayModel
```

`SettingsProgrammControl` пересчитывает видимость секции при загрузке и по
`SystemStateEvents.AdminRightsChanged`; сам `DelaySettingsControl` повторно проверяет роль перед записью.

### Административные утилиты

Меню `MainWindow.xaml:Admin` содержит отдельные команды, каждая из которых открывает
собственную вкладку рабочего пространства:

- `AdminViewModel.ServiceUtilitiesCommand`
  → `AdminServices.OpenServiceUtilities()`
  → `IWorkspaceService.AddControl("Сервисные утилиты", new ServiceUtilitiesControl(GetGptAsync, GetSwitchingDeviceAsync, GetRelaySwitchModulesAsync, GetMultimetersAsync, GetChassisAsync), TypeWindow.Settings)`;
- `AdminViewModel.DatabaseCommand`
  → `AdminServices.OpenDatabase()`
  → `IWorkspaceService.AddControl("База данных", new DataBaseView(), TypeWindow.Settings)`.

`ServiceUtilitiesControl` сохраняет экземпляры вложенных
  утилит при переключении;
  - `SetCommand` — отправка низкоуровневых команд и отображение общего потока
    `LoggerUtility.LogMessageWritten`; занимает всю область на собственной вкладке
    и переносится в постоянную правую панель при выборе другой утилиты;
  - `Ask.UI.Features.ServiceTools.Gpt.GPTPunchControl` → `GPTController` —
    ручное управление пробойной установкой; feature полностью находится в
    `Ask.UI`, не зависит от legacy `UI` или БД и получает
    `Func<Task<IBreakdownTester?>>` из `AdminServices`;
    каждая открытая вкладка хранит устройство в собственном `GptDeviceContext`,
    поэтому параллельные вкладки не разделяют статическое состояние;
    `GPTController` лениво создаёт и сохраняет контролы режимов ACW/DCW/IR/общих
    настроек; активные ACW/DCW/IR реализуют `IGptModeControl`, поэтому при выборе
    другого режима контроллер сначала переключает реальное устройство, затем
    деактивирует предыдущий режим в UI; при ошибке сохраняет прежнее состояние
    и возвращает выбор на прежнюю вкладку; `AdminServices.GetGptAsync`
    разрешает устройство через `BreakdownTesters.GetDevicesByNumberChassisAsync(1)`,
    `GPTPunchControl.Loaded` асинхронно вызывает переданный provider, а UI-операции проходят
    через `GptUiOperation`: отсутствие устройства, исключения транспорта и
    отрицательные результаты аппаратных команд записываются в
    `LoggerUtility.LogMessageWritten` и не распространяются в WPF UI thread;
  - `Ask.UI.Features.ServiceTools.Chassis.ChassisControl` — ручная сервисная
    утилита контроллера шасси: загрузка первого настроенного шасси через
    `AdminServices.GetChassisAsync`/`ChassisManagers.GetAllAsync`, инициализация,
    полный сброс, включение, выключение и проверка питания. Команды идут через
    обычные `IChassisManager.ConnectableManager` и `PowerManager`, поэтому в
    реальном режиме используются UDP-команды, а в Idle — тот же stateful
    `ChassisEmulatorProtocol`; результат и ошибки отображаются в панели и
    записываются в device log;
  - `Ask.UI.Features.ServiceTools.SwitchingDevice.SwitchingDeviceControl` —
    ручное управление УКШ без ввода протокольных команд: мультиметр по выбранной
    шине, ППУ, совместная коммутация ППУ и мультиметра, все шины, делитель,
    отдельные и общие реле, резисторы, конденсаторы и замыкание/размыкание
    выбранной цепи самоконтроля; список типов и контактов формируется через
    `ISelfTestCheckerDeviceBusCommutation.GetSupportedTestTypes()` и
    `GetValidBusContacts()`, а команда передаётся в `ExecuteSelfTestAsync()`;
    provider
    `AdminServices.GetSwitchingDeviceAsync`
    разрешает первое устройство через
    `SwitchingDevices.GetDevicesByNumberChassisAsync(1)` и передаёт только
    `ISwitchingDevice`; операции вызывают application adapters из properties
    устройства, обновляют программный список подключений, а исключения и
    отрицательные результаты записывают в постоянную консоль SetCommand;
    ПИНТ в этом сервисном UI по-прежнему показан как временно недоступный, хотя
    runtime `ConnectorManager` реализует команды ПИНТ для AB2/AB3; самоконтроль
    Б5-108 вызывает runtime API напрямую;
  - `Ask.UI.Features.ServiceTools.RelaySwitchModule.RelaySwitchModuleControl` —
    сервисное управление выбранным МКР первого шасси: одиночные точки,
    операции с аппаратной проверкой, диапазоны, перевод точки между шинами,
    коммутация шин, измеритель, общее отключение точек и отдельный самоконтроль
    выбранной точки. Список точек самоконтроля строится из диапазона
    `1..IRelaySwitchModule.PointCount`; запуск проходит через
    `ISelfTestCheckerModuleRelayControl.CheckPointAsync`, включая инициализацию,
    подготовку измерительного тракта, проверку ответа и финальное снятие коммутации. Provider
    `AdminServices.GetRelaySwitchModulesAsync` получает список через
    `RelaySwitchModules.GetDevicesByNumberChassisAsync(1)`; UI вызывает
    `IPointManager`, `IBusManager` и `IMeterManager`, а текущие подключения
    читает через `GetConnectedPoints()` и `GetConnectedBuses()`; в Idle те же
    операции проходят через `ModuleRelayControlEmulatorProtocol`;
    `BusManager.ConnectBusAsync` пропускает повторную команду и сообщение, если
    `BusConnectionStateStore` уже пометил шину подключённой.
  - `Ask.UI.Features.ServiceTools.Multimeter.MultimeterControl` — сервисное
    управление мультиметрами первого шасси через общий `IMultimeter`: выбор
    Keysight/В7-78/3, подключение, инициализация, сброс, установка режима и
    диапазона, ручные измерения сопротивления, AC/DC-напряжения, ёмкости,
    прозвонки и диода. `AdminServices.GetMultimetersAsync` получает приборы через
    `FastMeters.GetDevicesByNumberChassisAsync(1)`; измерения передаются
    соответствующему capability manager с `MeasurementRange`, результаты и
    ошибки публикуются в постоянную консоль SetCommand;
- `DataBaseView` — административный просмотр таблиц БД.

Файлы: `MainWindow/MainWindow.xaml`,
`MainWindow/ViewModels/AdminViewModel.cs`, `MainWindow/Services/AdminServices.cs`,
`UI/Controls/AdminPanel/ServiceUtilitiesControl.xaml(.cs)`,
`UI/Controls/AdminPanel/SetCommand.xaml(.cs)`,
`Ask.UI/Features/ServiceTools/Gpt/GPTController.xaml(.cs)`,
`Ask.UI/Features/ServiceTools/Gpt/GptUiOperation.cs`,
`Ask.UI/Features/ServiceTools/Gpt/IGptModeControl.cs`,
`Ask.UI/Features/ServiceTools/Gpt/Modes/*.xaml(.cs)`,
`Ask.UI/Features/ServiceTools/Chassis/ChassisControl.xaml(.cs)`,
`Ask.UI/Features/ServiceTools/SwitchingDevice/SwitchingDeviceControl.xaml(.cs)`,
`Ask.UI/Features/ServiceTools/RelaySwitchModule/RelaySwitchModuleControl.xaml(.cs)`,
`Ask.UI/Features/ServiceTools/Multimeter/MultimeterControl.xaml(.cs)`,
`Ask.UI/Shared/Controls/NumericComboBox.cs`, `Ask.LogLib/LoggerUtility.cs`.

Авторизация и Debug-зависимый UI описаны в
[Authentication and Debug access flow](#authentication-and-debug-access-flow).

Dialogs:

- `Message.MessageBoxCustom` — generic modal messages; поверхности, текст, кнопки и тень
  используют ресурсы `MessageBox*` из текущих `dark.xaml`/`light.xaml`, custom-темы
  наследуют их, а вопрос и основное действие используют фиолетовый акцент;
- ProtocolUI drawers/overlays — pause/retry/selection actions;
- `NotificationHostService` — non-modal notifications;
- `RoleLoginWindow` — authentication/loading startup UI.

UI thread handling uses `Dispatcher` in `MainWindow`, `ProtocolUI`, notification
host and crash state capture. Execution delegates run through `Task.Run`, while
protocol output marshals back into WPF controls.

## Error Handling Architecture

### Input field validation

Локальный формат первой и второй точки проверяет
`Ask.UI.Components.InputField.Controls.PointInput.Validate()`.
`PointInputRole` выбирает существующий `ErrorItem` первой или второй точки.

Числовой формат электрического параметра и активного поля напряжения проверяет
`ElectricalInput.Validate()`. `ElectricalInputRole` выбирает
`InvalidElectricalValue` или `InvalidVoltage`. Напряжение проверяется только при
`InputField.IsVoltageVisible` и должно быть целым числом; в module mode электрические
поля не участвуют.

Числовой формат активных полей времени проверяет `TimeInput.Validate()`.
`TimeInputRole` различает время выполнения и время нарастания и выбирает
`InvalidExecutionTime` или `InvalidRampTime`. Время выполнения проверяется только при
`InputField.IsTimeVisible`, время нарастания — при `InputField.IsTimeRampVisible`;
в module mode поля времени не участвуют. Время выполнения должно быть целым числом
от 1 до 60 секунд, время нарастания — числом от 0,1 до 10 секунд включительно.
Для ramp UI и Engine принимают точку или запятую как десятичный разделитель и
нормализуют значение перед `double.TryParse` с `InvariantCulture`.

`UIValidationHelper.EnsureValidMetrologyInputAsync()`
→ `IInputFieldAccessor.ValidatePoints()`
→ `InputField.ValidatePoints()`
→ оба `PointInput.Validate()` без раннего выхода
→ `IInputFieldAccessor.ValidateElectricalParameters()`
→ активные `ElectricalInput.Validate()` без раннего выхода
→ `IInputFieldAccessor.ValidateTimeParameters()`
→ активные `TimeInput.Validate()` без раннего выхода
→ каждый невалидный control самостоятельно включает визуальное состояние ошибки
→ `InputValidationResult.Errors`
→ каждая ошибка передаётся в `IMessageOutputService`.

После протоколирования `UIValidationHelper` выбрасывает ожидаемый
`InputValidationException`. `ActionExecutor.ExecuteTaskAsync()` обрабатывает его
отдельно без `LogException`, поэтому ошибки пользовательского ввода не создают
crash packages. Остальные исключения сохраняют прежний аварийный путь.

Проверки существования оборудования и уникальности двух точек остаются в Engine.

Последние успешно проверенные значения ввода сохраняются в process-local хранилище
`Ask.Core.Shared.Metadata.Static.MeasurementTestData`. Поток метрологии:
`UIValidationHelper.EnsureValidMetrologyInputAsync()`
→ полная проверка и построение `DataModel`
→ `MeasurementTestData.SaveMeasurementData(...)` с флагами реально активных полей
→ атомарное обновление snapshot под `lock`. Поток тестов МКР:
`UIValidationHelperLightweight.TryValidateAndParseInputAsync()`
→ проверка номеров модулей и диапазона
→ `MeasurementTestData.SaveModuleTestData()`
→ обновление только module-полей того же snapshot. При создании нового
`Ask.UI.Components.InputField.InputField` выполняется
`InputField.SetBaseData()` → `MeasurementTestData.GetData()`; метод возвращает копию
snapshot, включая независимые копии `PointModel`, после чего UI восстанавливает только
имеющиеся значения. Поэтому метрологический и модульный режимы не стирают значения
друг друга, а скрытые optional-поля не заменяют ранее сохранённый выбор значениями по
умолчанию.

Для девяти режимов `Ask.Engine.Tests.Metrology.Mode*` в
`EnsureValidMetrologyInputAsync(..., metrologyMode: ...)` после успешной проверки
формируется стартовый блок протокола:
`Запуск "{IInputFieldProvider.GetExecutionTitle()}"` → первая и вторая точки →
заданное значение с единицей из `CommandDisplayInfo` → только активные дополнительные
поля (время выполнения, время нарастания, напряжение, шина или группа шин).
`ProtocolUI.GetExecutionTitle()` возвращает фактический локализованный `Header`
открытого режима (например, `Режим КС`) с маршалингом в UI-поток.
`UIValidationHelper.BuildMetrologyInputMessages()` формирует строки, затем
`ShowMetrologyInputAsync()` выводит их через `IMessageOutputService` до первого
`Mode*.ConnectToEquipment()`.

Тот же стартовый блок включён для инженерных тестов СИ/ПИ (метод узла и групповой),
перекрёстного теста МКР и проверки сопротивления коммутатора. После успешной
валидации `IInputFieldProvider.SetExecutionInputParameters()` сохраняет фактически
выведенные строки в `ActionSettings.InputParameters`. При завершении теста
`InspectionProtocolBuilder.Build()` вставляет раздел `Введённые данные` перед
`Заключением`; потоковый и итоговый протокол используют один набор значений.
Экранный протокол `CrossConnectionTests` выводит только этап, номер точки и результаты
проверок подключения/отключения. `DeviceMessages` и `EquipmentMessages` используют
общую политику `DeviceDisplayConfig.ShouldDisplayOperationResult()`: ошибки оборудования
выводятся всегда, успешные служебные операции — только при включённом параметре
`ShowDeviceExecutionParameters`. `CrossConnectionTests` передаёт исходный
`IUserInteractionService`, поэтому отмена и интерактивный повтор остаются в общем потоке.
Каждый этап публикуется как командный заголовок начала блока, поэтому его точки и
результаты отображаются в отдельной сворачиваемой секции экранного протокола.
В холостом режиме без измерительной и аппаратной симуляции ошибок
`CrossConnectionTests` локально использует ожидаемое состояние цепи; при включении
любой симуляции ошибок и в реальном режиме проверяется фактический ответ измерителя.
Точный известный повреждённый шаблон итогового протокола (три защищённых заголовка без переводов строк) заменяется штатным шаблоном при загрузке/сохранении. Пользовательские шаблоны и шаблон с ошибками не заменяются. Редактор защищает разделитель каждой обязательной строки.

Обе темы `Ask.UI/Resources/Assets/SyntaxHighlighting/{Dark,Light}/MKI_RESULT_PROTOCOL.xshd`
подсвечивают заголовок раздела и все формируемые названия входных параметров цветом
`ProtocolMain`, а единицы `Ом/кОм/МОм/ГОм`, `В/мВ/кВ`, `А/мА`,
`пФ/нФ/мкФ` и `с` — цветом `MeasurementUnit`. Для полей итогового протокола ПК
используются `FinalProtocolAccent` и жирный `FinalProtocolCaption` (подписи времени и заключения):
`#4EC9B0` в тёмной и `#2B91AF` в светлой теме. Старые заголовки проверок сохраняют `ProtocolMain`.
Для значений даты и времени используется `FinalProtocolTime`: `#FFD702` (тёмная) и `#1F377F` (светлая).
Записи `ERR<n>` и `DOC` имеют отдельный набор подсветки номера, мнемоники, логических точек,
адресов, разделителей и сопротивления. Красный `ERR<n>` и `[БРАК]`: `#FF756C` / `#B3262D`. Метка `DOC`: `#A9B5C3` / `#546780`;
номер и мнемоника подсвечиваются также в заголовке без двоеточия.
Текст итогового протокола читает журнал сообщений команд выполнения в порядке поступления. Номера присваиваются только ERR; DOC сохраняет свой текст, включая переводы строк. Совпадающий с ERR текст DOC той же команды по-прежнему скрывается. Прямое заполнение старых словарей не несёт информации о порядке.

### Translation and validation

Typed `ErrorItem`/`WarningItem` originate from parsers, post-analyzers and
`Ask.Core.Services.Errors.Translation`. They retain source/formatted line metadata
and are displayed in translator/runner error lists.

### Equipment error flow

#### Отсутствие ответа устройства

`Ask.Core/Services/Errors/Device/DeviceNoResponseException.cs` сохраняет имя/адрес
устройства, команду и время ожидания. UDP для МКР/УКШ/шасси, TCP и COM при ожидании
ответа, USB/VISA при таймауте запроса выбрасывают этот тип вместо строки/пустого
результата. Команды с `timeout <= 0` на UDP/TCP/COM не требуют ответа и не считаются
таймаутом. ViewPower/ИБП и МИНТ сохраняют прежний путь.

Внешние пятисекундные защиты `HardwareWatchdogProtocol` и `ModeSelectingDeviceProtocol`
также формируют `DeviceNoResponseException` при превышении длительности операции, если им передан
`device`. Фабрики эмуляторов передают МКР/УКШ/шасси/мультиметр/GPT; runtime watchdog
передаёт Keysight/В7-78/3 и GPT. Это относится и к protocol-вызовам с `timeout = 0`:
внутренний транспорт может не ожидать ответ, но зависание вызова остаётся отсутствием
завершения операции устройства. Вызовы watchdog без `device` сохраняют `TimeoutException`.
После таймаута watchdog наблюдает позднее завершение нижележащей задачи, исключая вторичный
`UnobservedTaskException` и дублирующий crash-report.

Оба `AdapterMeasurementExecutor` (`Ask.Device.Runtime/Function/Base/Multimeter/Measurements/Common/AdapterMeasurementResult.cs`
и `Ask.Device.Application/Execution/AdapterMeasurementResult.cs`) пропускают исключение без превращения в `-1` или
неуспешное измерение, сохраняя установленное число автоматических попыток.
`MeasurementBase`, прозвонка и GPT ACW/DCW/IR adapters передают ему `messageService`;
executor оборачивает аппаратный вызов в `UserActionHelper` для интерактивного повтора
при отсутствии ответа. Обычный неуспешный результат возвращается прежнему обработчику.
`DeviceNoResponseException.ToMessage()` формирует обычную строку
`DeviceDisplayName : Operation [СБОЙ ОБМЕНА]` без технического текста исключения.
`Transport.ExecuteOperationAsync` сохраняет названия подключения/инициализации/сброса;
`ModuleRelayControlQueryExecutor.QueryAsync` берёт название из
`ModuleRelayControlResponseProcessor.GetOperationName`; измерительные executors
сохраняют свой `operationName`, `DeviceResetService` — «Сброс устройства».
Если контекст ещё не задан, используется «Обмен с устройством».
Команда, timeout и inner exception сохраняются в исключении и логах.
`UserActionHelper` публикует `exception.ToMessage()` со статусом
`ShowMessageModel.MessageType.NoResponse` и запрашивает Repeat/Finish без Continue,
включая выполнение внутри команды программы контроля. В обязательной финализации
ожидание оператора не добавляется. Команда получает результат только после ответа
на повторную попытку. Прямое необработанное исключение ловит `ActionExecutor`,
показывает строку устройства/операции и помечает выполнение прерванным. Кнопка питания
обрабатывает тип локально вместе с транспортными ошибками.

`Ask.Core/Services/Devices/DeviceResetService.cs` сохраняет классификацию и при
адресном финальном сбросе: отсутствие ответа не преобразуется в обычный неуспешный
результат с `[БРАК]`. В mandatory finalization сообщение выводится без ожидания
оператора; вне неё отдельный выбор не разрешает Continue при отсутствии ответа.

`NoResponse` добавлен в конец `MessageType` с сохранением прежних числовых значений.
Экранный маркер — `[СБОЙ ОБМЕНА]` (яркий красный `#FF3333`), в том числе для измерительных записей;
форматы snapshot сохраняют статус штатной сериализацией. `ProtocolEntryOutputService`
накапливает отсутствие ответа независимо от опции накопления обычных ошибок и
передаёт тип в `ActionExecutor.AddError` → `TestError.IsNoResponse`.
`InspectionProtocolBuilder` выводит этот тип без `[БРАК]`. Группа команды, завершённая
с отсутствием ответа и без обычных ошибок, сохраняет неопределённый результат
`CommandExecutionHasErrors = null`. МКР/УКШ response checkers разбирают только
полученные ответы; неисправность по корректному ответу сохраняет прежний статус.

```text
raw manager/protocol failure
→ false/empty response or exception
→ UDP transport failure: UdpProtocol closes the client and throws DeviceTransportException
→ or IdleHardwareErrorSimulator failure with the same method contract
→ application adapter / MeasurementBase
→ UserActionHelper.GetRunWithUserRepeatAsync
→ IUserInteractionService.WaitUserActionAsync
→ ProtocolUI shows Repeat/Finish
→ Retry invokes the same captured equipment delegate through the same adapter
→ successful retry keeps the dialog and enables Repeat/Continue/Finish
→ Continue returns the last actual typed result without another equipment call
→ Finish raises cancellation into the normal ActionExecutor finalization path
→ executor catches only when local recovery is defined
→ otherwise CommandExecutionManager emergency КЦ
→ ActionExecutor finalization
```

`UserActionHelper` is the central reusable retry/user-decision mechanism.
An initial successful call has no additional UI. Hardware failure always waits
for the operator regardless of `ExecutionConfig.StopOnError`; `Continue` is
available only after the latest attempt produced a valid equipment response.
Retries are unlimited, and each retry passes through the original adapter,
logging, protocol output and driver chain.

Любое аппаратное исключение, дошедшее до `UserActionHelper`, записывается
в execution-протокол до показа интерактивных действий, если неудачная попытка ещё
не сформировала строку сама. Для `DeviceNoResponseException` сохраняется отдельный
статус `NoResponse`; остальные типы публикуются как ошибка. Это делает причину видимой,
сохраняя тот же Repeat/Finish flow. UDP receive timeouts for
MKR/UKSh/chassis use the separate NoResponse path above; MINT retains the
legacy warning-string contract. Automatic transport retry is intentionally
limited to `10055` during send, because resending after an uncertain receive could
execute an equipment command twice.

`UI/Components/PowerButton.xaml` отображает четыре визуальных состояния через Tag внутренней
`PowerActionButton`: Disconnected (нейтральная поверхность), Connected (красная поверхность и
иконка питания), Loading (вращающееся кольцо) и Cancel (крестик при повторных попытках).
`SetDisconnectedState`/`SetConnectedState` задают прежнее active-состояние и новый Tag;
`SetLoadingState` выбирает Loading/Cancel по существующему hasError. VSM отвечает за
наведение/утопленное нажатие/недоступность. Storyboard кольца работает только при Loading
и IsVisible, снимается при скрытии/смене состояния. Кнопка сохраняет прежний Click-маршрут,
подсказки, cancellationToken и выбор реального оборудования; размеры 32×32.

Вне execution-протокола нижняя кнопка питания использует отдельную локальную границу ошибок:

```text
PowerButton.{PowerButtonClick,StartPowerAsync,StopPowerAsync}
→ StartPowerSequenceAsync
  → EnsureConfiguredUpsPowerAsync
  → TryInitializeChassisAsync
    → IChassisManager.ConnectableManager.InitializeAsync
    → failure: ShowChassisConnectionError and return before module access
  → PowerManager.VerifyPowerAsync
  → absent power: PowerManager.StartPowerAsync → countdown → TryConnectAsync
  → absent confirmation: HandleConnectionErrorAsync (up to three retries)
  → confirmed power only: ResetConfiguredDevicesAfterPowerStartAsync
    → configured modules InitializeAsync → ResetAsync
→ StopPowerSequenceAsync
→ ManagerChassis.PowerManager.{VerifyPowerAsync,StartPowerAsync,StopPowerAsync}
→ ChassisQueryExecutor.QueryAsync
→ ModeSelectingDeviceProtocol → HardwareWatchdogProtocol → UdpProtocol
→ DeviceTransportException
→ PowerButton.HandleTransportError
→ восстановление прежнего connected/disconnected состояния кнопки
→ MessageBoxCustom: имя шасси и рекомендация проверить сеть/кабель
```

Здесь `PowerManager` в рабочем режиме вызывает `UserActionHelper` без
`IUserInteractionService`, поэтому интерактивный Repeat/Finish не создаётся и typed
transport exception намеренно доходит до `PowerButton`. UI перехватывает его до
глобального `DispatcherUnhandledException`; прочие типы исключений не маскируются.
При включении `PowerButton` не инициализирует и не сбрасывает дочерние модули, пока
шасси не подтвердило собственную инициализацию и наличие питания. Отрицательная
инициализация и отсутствие питания после трёх повторов завершают sequence локально.

Исключение составляет одна попытка команды программы контроля. Пока активен
`ControlProgramCommandExecutionContext`, вложенные adapters/managers выполняются
один раз и возвращают результат без собственного интерактивного цикла, а
`ProtocolPostOutputController` не ставит выполнение на паузу по отдельной записи
`Error`. После возврата `ICommandExecutor.ExecuteAsync` решение принимается в
`CommandExecutionManager` для всей команды. Повтор сохраняет экранный протокол
выполнения со всеми шагами и попытками, но откатывает `ProtocolModel` протокола
результатов и отложенные `ErrorItem` предыдущей попытки, после чего заново
вызывает тот же executor. Метрология, инженерные тесты и самоконтроль этот
контекст не создают и сохраняют прежнее поведение `UserActionHelper`.

Для запуска из `UI/Controls/Runner/RunControl.xaml` шестерёнка в панели
`Ask.UI/Controls/ProtocolNew/ProtocolUI.xaml` открывает runtime-переключатели
`RepeatMeasurement` и `StopOnError`. Изменение каждого переключателя обновляет
`ExecutionConfig` и сохраняет общую модель через `ExecutionConfig.SaveExecutionModel`
и `ExecutionConfig.SaveExecutionAsyncEvent` (регистрация БД в
`MainWindow/Init/DatabaseInitializer.cs`). Событие `ExecutionModelSaved` синхронизирует
эти флаги с открытым `UI/Controls/Settings/Execution/ExecutionControl`; остальные
поля страницы сохраняют собственный draft. В начале каждой попытки команды
`ControlProgramCommandExecutionContext.Enter` сохраняет настройки команды в AsyncLocal
scope для совместимости со вложенными путями. При принятии решения `UserActionHelper`
снимает актуальное значение `RepeatMeasurement` один раз на вызов; текущая операция
сохраняет это решение, следующая операция в той же команде получает новое значение.
`ProtocolUI.WaitUserActionAsync` и `ConfirmControlProgramCommandRetryAsync` читают
актуальный `StopOnError` в момент решения, не используя устаревший snapshot.
`ProtocolPostOutputController` перечитывает `StopOnError` при каждой новой ошибочной
строке вне контекста команды.
`RunControl.xaml.cs`
включает runtime-настройки для экземпляра `ProtocolUI`. `ProtocolButtonController`
показывает шестерёнку только в состояниях панели `Ready` (до старта) и `Paused`;
в `Running`, интерактивных состояниях обработки ошибки и после скрытия панели
она скрыта. При скрытии шестерёнки контроллер также закрывает открытый popup.
Настройки:
`Ask.Core/Services/Config/AppSettings/ExecutionConfig.cs`; snapshot:
`Ask.Core/Services/UI/ControlProgramCommandExecutionContext.cs`.

В самоконтроле УКШ `SelfTestRetryHelper.CheckRelayStateAsync` публикует результат
проверки реле с `skipPause: true`: строка `[ERR]` сохраняется, но общая
`ProtocolPostOutputController`-пауза не перехватывает управление до возврата
результата. После этого `UserActionHelper` показывает штатные интерактивные
действия согласно `StopOnError`, не подменяя их кнопками пошагового режима.
`SelfTestProcessManager.PerformRelayTestAsync` передаёт
`deviceTask: true`, поэтому отрицательный результат проверки реле не считается
допустимым продолжением: Repeat заново вызывает `CheckContinuityAsync`.

Вне `ControlProgramCommandExecutionContext` measurement verdicts use a separate branch:

```text
valid measurement response
→ Engine range/tolerance comparison
→ in range: continue without UI
→ out of range + StopOnError OFF: retain failure result and continue
→ out of range + StopOnError ON: Repeat/Continue/Finish
→ Retry hardware failure: Repeat/Finish
→ next valid measurement response: Repeat/Continue/Finish
```

Once measurement interaction has opened, a valid retry stays interactive even
when its value is now in range. `EquipmentExecutionContext` suppresses all
Retry/Continue/Finish requests during emergency `КЦ` and `ExecutionFinalizer`;
errors there are logged and the remaining mandatory actions continue.

Измерительные делегаты передают `measurementTask: true` в `UserActionHelper`.
При включённом `SettingsExecutionDto.RepeatMeasurement` отрицательный результат
принудительно вызывает блокирующий `IUserInteractionService.WaitRetryOrContinueAsync()`
и открывает выбор действия независимо от `StopOnError`. Для такого делегата разрешён вложенный повтор даже внутри
`ControlProgramCommandExecutionContext`: повторно выполняется только измерение,
а не весь `ICommandExecutor`. При выключенной настройке контекст программы
контроля по-прежнему подавляет вложенный интерактивный цикл.
В попарной ветке ЭХТ `PairwiseFirstPointCheckerAlt` сохраняет текущую коммутацию
до решения оператора. Повтор заново читает сопротивление и рассчитывает
компенсированный результат; переключение точек выполняется только после принятия результата.
Adapters/managers сохраняют существующие проверки `DeviceDisplayConfig`, после чего
`DeviceMessages` централизованно формирует и публикует device-результат.
Typed factories are grouped in `Ask.Core/Services/Errors/Device/`.

### Execution errors

Executors add logical failures to `ProtocolModel.Errors` and call
`CommandExecutionManager.AddErrorMethod` for UI issues. Exceptions escape to
`CommandExecutionManager`, trigger emergency `КЦ`, then reach `ActionExecutor`.
Cancellation/step interruption is recognized separately to avoid misleading error
text.

### Database errors

Provider CRUD services throw DB/duplicate exceptions from
`Ask.Core/Services/Errors/DataBase`. Startup initialization logs and rethrows
inside Provider; shell startup wrapper logs and returns `null`. Corrupt SQLite is
moved to `.damaged_<timestamp>` before recreation.

### Global errors

`App` registers WPF dispatcher, AppDomain and TaskScheduler handlers. Crash package
creation passes a 30-second cancellation token and falls back to a plain log file
if diagnostics services are unavailable. This is cooperative cancellation, not a
hard bound on synchronous waiting: `App.CreateCrashPackage` blocks with
`GetAwaiter().GetResult()`, including on the Dispatcher thread. `JsonFileWriter`
has an implicit context-capturing await in `await using`; `ScreenshotCollector`
also needs the Dispatcher. These can block crash reporting and freeze the UI.
[Confirmed reproduction and call chains](investigations/docking-freeze-2026-10-29.md)
are maintained with the isolated `tools/DockingFreezeRepro` harness. No production
fix is included in that investigation. A separate confirmed UI lifetime defect
previously left a child NativeFloatingWindow alive after closing a DockItem hosting
RunControl; dragging it called PointToScreen on the disconnected child DockControl.
Current RunControl handles the owning DockItem's Close state and closes its unified
docking layout; see [Runner docking layout](#runner-docking-layout).

## Events and Callbacks

Central bus:

```text
*EventAdapter.Raise...
→ EventAggregator.Publish<TEvent>
→ static subscriber list
→ MainWindow event binder / UI control / state manager handler
```

Architecturally significant flows:

- `SystemStateEventAdapter.PowerChanged/LockedChanged/ControlProgramActiveChanged`
  → `SystemStateManager` and `StateEventsBinder` → buttons, menu and shell lock;
- `DeviceEngine` CRUD / committed configuration import
  → `SystemStateEventAdapter.RaiseDeviceConfigurationChanged`
  → `ExecutionControl` dynamically rebuilds hardware-error simulation cards;
- `ExecutionEventAdapter.StepByStepModeChanged`
  → `ActionExecutor.StepMode`;
- breakpoint adapters → `RunControl` model/editor synchronization;
- `CommandDrawerEventAdapter` request/result → paused command selection;
- editor/file adapters → `UiEventsBinder`, workspace opening/closing and external
  file activation;
- `ExecutionConfig.IdleModeChange` → `StateEventsBinder.OnIdleModeChange`;
- `ProtocolConfig.SaveProtocolAsyncEvent` and other config save events
  → DB static settings facades;
- `LoggerUtility.ExceptionLogged`/callback → `IExceptionDiagnosticReporter`;
- `Transport.IsReset` → local state reset for points and buses of the addressed device;
- `ActionExecutor.StartProcessing` → execution-state consumers;
- `ThemeSettings.ThemeChanged`/`LanguageSettings.LanguageChanged` → UI refresh.
- `RoleAuthorizationConfig.SetCurrentRole/Clear`
  → `DebugAccessConfig.NotifyCurrentRoleChanged`
  → `SystemStateEvents.DebugRightsChanged`
  → DEBUG-колонки уже открытых ErrorList controls.

`ApplicationLifecycleManager` constructs `SystemEventsBinder`, `UiEventsBinder`
and `StateEventsBinder`, then calls `ApplicationEventsBinder.BindAll`.

## Background Operations

| Mechanism | Start | Work | Stop/lifetime |
| --- | --- | --- | --- |
| Startup initialization | `App.OnStartup` `Task.Run` | DB, host, help startup in parallel with login | awaited before main UI |
| Single-instance pipe server | `SingleInstanceManager.CheckOrSignal` | accept ACTIVATE/OPENFILE requests in loop | process lifetime |
| Application clock | `ApplicationClockService.Start` | `System.Threading.Timer` publishes time state | `App.OnExit → Stop` |
| Host/diagnostic bridge | `AppHost.StartAsync` | connects static command history to service | host/process lifetime |
| Initial chassis lookup | `PreStartupInitializer` fire-and-forget Task | warms first chassis/tester access | one-shot, exceptions caught |
| Execution session | `ActionExecutor.ExecuteTaskAsync` | `Task.Run(StartDelegate)` with cancellation | `FinalizeAsync`/`StopAsync` cancels and disposes session |
| Device protocol waits | Real `ModeSelectingDeviceProtocol` calls plus COM/TCP/UDP/USB queries | 5-second outer watchdog, semaphore-protected I/O and transport timeout polling; UDP keeps one socket per runtime device and recreates it after timeout, cancellation, endpoint change or I/O failure | linked cancellation; caller resumes with `TimeoutException`; UDP `10055` send gets one bounded retry |
| Help server | `HelpServer.EnsureStarted` | Kestrel static-file host | `App.OnExit → HelpServer.Stop` |
| Archive refresh | `ArchiveControl` DispatcherTimer | refresh archive lists plus background I/O | view lifetime |
| Role keyboard layout | `RoleLoginWindow` DispatcherTimer | keyboard layout monitoring | window lifetime |
| Workspace click timer | `MultiEditorControl` DispatcherTimer | double-click discrimination | control lifetime |
| Live source diagnostics | оба `TextEditorUI` → `LiveDiagnosticsController`, отменяемая задержка 400 мс + Task.Run | immutable текстовый снимок; один анализ и построение `DiagnosticSnapshot` через SemaphoreSlim; UI меняет ссылку, кэширует геометрию viewport и виртуализирует hover | edit/document replacement/Unloaded и отключение обоих подчёркиваний отменяют запрос; Loaded/включение настройки перезапускают; cancellation между командами, этапами и при индексации |
| Logged exception reporter | `ExceptionDiagnosticReporter` bounded Task.Run | asynchronous crash package | throttled/timeout-limited |

`MeasureHelper.MeasureAsync` выполняет фактический GPT-поток через
`MeasureFullTimeAsync`: тот отправляет `FUNC:TEST ON`, затем опрашивает `MEASURE ?` с
интервалом 100 мс до ответа, отличного от промежуточного `TEST`. Для IR при
`waitFullTime == false` сначала устанавливается `TestTime = 1` и выполняется пробное
измерение; `PASS` сразу возвращается, а при другом конечном статусе устанавливается нижний
предел `1`, восстанавливается `TestTime` из `breakDown.Time.GetTargetTime()` и запускается
основное измерение. `TargetTime` — отдельное поле `TimeManager`, поэтому его обязан задать
исполнитель при настройке команды; helper его не перезаписывает. Перед отправкой
`mode.Time.SetTestTimeAsync(value)` вызывается `device.Time.SetTargetTime(value)`:
`SiCommandExecutor.SetupAsync`, `PiCommandExecutor.SettingBreakdown` (обе ACW/DCW-ветки),
`Ask.Engine/Tests/Metrology/{ModePiAcw,ModePiDcw,ModeCI}.cs` → `ConfigureMeter`,
узловые/групповые тесты ПИ/СИ (`Tests/{NodeMethod,MethodExecutor}/{PI,Si,CI}/`),
`SelfTestManager` и ручные режимы `Ask.UI/Features/ServiceTools/Gpt/Modes/`.
Это обязательный шаг подготовки: `TimeManager` изначально содержит -1;
неустановленный либо устаревший TargetTime раньше отправлялся прибору при запуске измерения.
Удалённое в commit `7ae82f7e` автоматическое заполнение внутри helper не восстановлено,
чтобы предварительный IR-тест на 1 секунду не заменял выбранную длительность основного теста.
Регрессионная проверка порядка и повторной настройки ПИ ACW/DCW:
`Ask.Engine.UnitTests/Tests/Metrology/PiTargetTimeTests.cs`.
`MeasureFastPollingAsync` остаётся private legacy-методом и текущим
потоком не вызывается.
Long-running loops in metrology/GPT measurement helpers are bounded by
cancellation, timers or device conditions; inspect the concrete mode before
changing stop semantics.

## Database Architecture

Provider: EF Core 9 + SQLite. Database path is
`AppContext.BaseDirectory/Resources/app.db` via internal `DbPathResolver`.

`AppDbContext` partials:

- `Ask.DataBase.Provider/Context/AppDbContext.Device.cs`: chassis, relay modules, sources,
  switching devices, meters, breakdown testers, racks, UPS;
- `Ask.DataBase.Provider/Context/AppDbContext.Settings.cs`: protocol, execution, hotkeys, UI and device-display
  settings.

Data path:

```text
UI/Engine
→ Ask.DataBase.Engine static facade or settings facade
→ DeviceEngine / provider DTO service
→ CrudService<TDto>
→ new AppDbContext
→ DbSet<TDto>
→ SQLite Resources/app.db
```

Migrations live in `Ask.DataBase.Provider/Migrations/`.
`DatabaseInitializationService` also contains explicit compatibility DDL for old
schemas; a migration change must account for both normal migration and supported
legacy adoption behavior. `SettingsExecutionDto.ErroneousMeasurementType` remains
mapped to the existing `Execution.IsErrorSimulationMode` INTEGER column; persisted
values `0/1` retain `None/Rnd` compatibility without a schema migration.
`AddPerDeviceHardwareFailureSimulation` adds
`IsHardwareFailureSimulationEnabled` to every device table; the matching
compatibility step adds any missing columns before device rows are loaded.

Runtime device cache uses `(requested interface, Id)` and query caches for
GetAll/chassis lists. Create/update/delete invalidate relevant caches; startup
clears and warms them. `DeviceCache` disposes resource-owning devices when they are
removed, replaced or cleared. `DeviceEngine.UpdateInternalAsync` removes the old cached
instance in `finally`, so a GPT configuration update releases its COM port after success,
provider error and cancellation; a later query builds a fresh runtime instance from the DB.

## Configuration

| Runtime config | Persisted DTO/table | Load/save bridge | Major consumers |
| --- | --- | --- | --- |
| `ExecutionConfig` | `SettingsExecutionDto` / `Execution` | `ExecutionSettings`, `MainWindow.Init.DatabaseInitializer` | ActionExecutor, Engine and Idle mode; measurement-error mode; `RepeatMeasurement` enables retry of explicitly marked equipment measurements. Hardware-error selection is persisted per device row by `ExecutionControl` |
| `ProtocolConfig` | `SettingsProtocolDto` / `SettingsProtocol` | `ProtocolSettings` | protocol templates, output visibility, print |
| `UserInterfaceConfig` | `UserInterfaceDto` / `UserInterface` | `UserInterfaceSettings` | MainWindow, theme/menu UI |
| `DeviceDisplayConfig` | `DeviceDisplaySettingsDto` | `DeviceDisplaySettings` | adapters and device messages, including persisted visibility of delay messages |
| `ThemeSettings` | value inside UI config | startup/UI save flow | resources and shell |
| `LanguageSettings` | application settings/resources | startup | localization |
| `RoleAuthorizationConfig` | role/credential files | login/configurator | current session role, menu/archive permissions and Debug derivation |
| `DebugAccessConfig` | derived session state | `RoleAuthorizationConfig.CurrentRole` | protocol debug source and ErrorList DEBUG-column visibility |
| `AppDelays` | `DelaySettings` / `Settings/delaySettings.yaml` | `DelaySettingsFileService`, `YamlService<DelaySettings>` | задержка после испытания ППУ; зарезервированные задержки до/после команды МКР |

Config managers are static global state. Their save events are subscribed once in
startup; changes from settings controls update the static model and asynchronously
write through to SQLite.

## Shared Contracts and DTO

`Ask.Core.Shared.DTO.Devices.Breakdown.VoltageRange`
(`Ask.Core/Shared/DTO/Devices/Breakdown/VoltageRange.cs`) — модель диапазона установки
напряжения: `MinVoltage`, `MaxVoltage` (ограничение системы), `Step` от минимума и
`Exceptions` — отдельные допустимые напряжения вне сетки шага, но внутри диапазона.
Все значения в вольтах; `IsAllowed` проверяет границы, шаг от минимума и исключения,
`Clone` создаёт независимую копию списка. `IBreakdownMode<TConfig>` содержит `VoltageRange`;
`BreakdownTesterDto` сохраняет `AcwVoltageRange`, `DcwVoltageRange`, `IrVoltageRange`.
Старые scalar properties удалены; [подключение диапазонов](#breakdown-voltage-ranges).

Main contract groups:

- `Shared/Interfaces/DeviceInterfaces` — `IDevice`, `IConnectable`,
  `IDeviceProtocol`, equipment interfaces and capability interfaces;
- `Shared/Interfaces/UiInterfaces` — interaction, protocol output, input/highlight
  abstractions used by Engine without concrete controls;
- `Shared/Interfaces/ExecutionInterfaces` — execution/pause/run contracts;
- `Shared/Metadata/View/EditorHost` — editor/workspace/run/translation service
  boundaries between `MainWindow` and `UI`;
- `Shared/DTO/Devices` — EF entities, device materialization data and common
  measurement parameters (`Measurements/MeasurementRange`); общий результат ответа ППУ
  `Breakdown/BreakdownMeasurementResponse` хранит типизированный
  `BreakdownMeasurementStatus Status`, `Value` и `Unit` для ACW/DCW/IR.
  Парсер GPT и IR runtime используют общий тип, но `IMeasurable.MeasureAsync` пока сохраняет
  прежний возврат только измеренного значения и единицы;
- `Shared/DTO/Settings` — persisted configuration;
- `Shared/DTO/Protocol` — `ProtocolModel`, `ShowMessageModel` and action settings;
- `ControlCommandAnalyser/Model` — parsed command models passed from translation
  into execution.

Important data flows:

```text
Settings DTO → static Config → Engine/device branch
Device DTO → DeviceFactory/Mapper/Composer → IDevice runtime object
source text → BaseCommandModel list → CommandExecutionContext → executor
ShowMessageModel → ProtocolUI → history files / inspection builder
ErrorItem → translator/runner ErrorList
```

## Key Types Index

| Type | Kind | Project | Responsibility | Section |
| --- | --- | --- | --- | --- |
| `IPowerSupply` | interface | Ask.Core | внешний источник питания: отдельные менеджеры уставок напряжения/тока, выхода и измерений | [Power supply contracts](#programmable-power-supply-contracts) |
| `PowerSupplyDto`, `PowerSupplyDtoService`, `PowerSupplyMapper`, `PowerSupplies` | DTO / CRUD / mapper / facade | Ask.Core / Ask.DataBase.Provider / Ask.DataBase.Engine | сохранение и восстановление внешних источников выбранного тестера, включая настраиваемые пределы и шаги U/I | [Power supplies](#programmable-power-supply-contracts) |
| `PowerSupplyControl` | WPF service control | Ask.UI | root-управление настроенным источником: уставки, выход и измерения | [Power supplies](#programmable-power-supply-contracts) |
| `PowerSupplySettingsControl` | WPF configuration control | Ask.UI | XAML-форма TCP-порта и настраиваемых пределов U/I; отображает ток в мА и переносит в DTO в А | [Power supplies](#programmable-power-supply-contracts) |
| `B5108`, менеджеры `Function.B5108` | device / managers | Ask.Device.Runtime | Б5-108: LAN/SCPI, последовательные операции, программный шаг, readback и Idle | [Power supply contracts](#programmable-power-supply-contracts) |
| `PowerSupply.Capabilities.IVoltageManager`, `ICurrentManager` | interfaces | Ask.Core | программный шаг и диапазон, запись/чтение уставок в В/А | [Power supply contracts](#programmable-power-supply-contracts) |
| `PowerSupply.Capabilities.IOutputManager`, `IMeasurementManager` | interfaces | Ask.Core | управление выходом и измерение фактических U/I | [Power supply contracts](#programmable-power-supply-contracts) |
| `ReleaseNotesReader` | catalog reader | Ask.Support | чтение, строгая проверка JSON и числовая сортировка выпусков без запуска справки | [Release notes](#release-notes-catalog) |
| `ReleaseNotesReadStateStore` | file storage | Ask.Support | атомарные отметки просмотренных версий по ролям, межпроцессный Mutex и Changed | [Release notes](#release-notes-catalog) |
| `ReleaseNotesPrompt` | WPF control | Ask.UI | кнопка текущей версии пустого экрана до просмотра, синхронизация роли и отметок | [Release notes](#release-notes-catalog) |
| `InactivityLockPolicy` | policy | Ask.Core | монотонный отсчёт бездействия, запрет при занятом контуре | [Auto lock](#automatic-inactivity-lock) |
| `ExecutionRunGuard` | execution guard | Ask.UI | общий слот выполнения, snapshot занятости и последнего завершения | [Auto lock](#automatic-inactivity-lock) |
| `CalendarNoteService` | file storage service | Ask.Core | общие заметки календаря, атомарный JSON и межпроцессная синхронизация | [Calendar notes](#calendar-notes) |
| `CalendarControl` / `CalendarViewModel` | WPF control / view model | UI | выбор даты, отметки заметок и опциональный CRUD общих записей | [Calendar notes](#calendar-notes) |
| `App` | WPF application | MainWindowProgram | process startup/global failure handling | [Entry Points](#entry-points) |
| `PreStartupInitializer` | bootstrapper | MainWindowProgram | DB, host, DI, help startup | [Dependency Injection](#dependency-injection) |
| `AppServices` | manual composition | MainWindowProgram | shell services/ViewModels | [Dependency Injection](#manual-composition) |
| `MainWindow` | View/shell | MainWindowProgram | top-level UI and lifecycle | [UI Architecture](#ui-architecture) |
| `MultiEditorControl` | workspace View | UI | editors/tabs/user controls | [UI Architecture](#ui-architecture) |
| `FileManager` | service composer | UI | workspace services | [UI Architecture](#ui-architecture) |
| `IEditorDocumentService` / `UI.Services.FileManager.FileService` | contract / document service | Ask.Core / UI | открытие, сохранение и единое подтверждение закрытия всех документов | [Document saving](#document-saving-and-close-confirmation) |
| `DocumentTextState` / `FileCompareService` | state helper / service | UI | content-based modified-state с нормализацией BOM и переводов строк | [Document saving](#document-saving-and-close-confirmation) |
| `SaveFileManager` | document persistence coordinator | UI | атомарная запись, снимок сохранённого текста, Save As, backup и подтверждение закрытия | [Document saving](#document-saving-and-close-confirmation) |
| `TranslationInputNormalizer` | translation input helper | UI | создаёт технически нормализованную копию входа транслятора без изменения исходного редактора | [Document saving](#document-saving-and-close-confirmation) |
| `FileCompareSelectionControl` | WPF control | Ask.UI | выбор открытых редакторов и отображение построчного diff через DiffPlex | [Сравнение файлов](#file-comparison-ui) |
| `ITextSearchTarget` / `IReplaceTextSearchTarget` | contracts | Ask.Core | подключение чтения, подсветки, переходов и опциональной замены для произвольного компонента | [Поиск](#pluggable-text-search) |
| `TextSearchEngine` / `TextSearchSession` | engine / session | Ask.Core | буквальный поиск по снимкам, отмена, навигация, обновление и замена | [Поиск](#pluggable-text-search) |
| `SearchTarget` | WPF adapter binding | Ask.UI | разрешение подключения для нового интерфейса поиска | [Поиск](#pluggable-text-search) |
| `RunControl` | execution View | UI | launches control programs | [Execution Engine](#execution-engine) |
| `ShowMessageModel` | shared protocol DTO | Ask.Core | хранит содержимое, статус и признаки записи; `IsMeasurement` выбирает `[НОРМА]/[БРАК]` вместо неизмерительных `[ОК]/[ERR]` без общего изменяемого состояния | [Protocols](#protocols-and-file-formats) |
| `ProtocolUI` | View + adapter | Ask.UI | execution controller and protocol output | [Protocols](#protocols-and-file-formats) |
| `CommandMessages` | static facade | Ask.Protocol.Messages | проверяет настройки видимости этапов, формирует и выводит начало программы контроля, сообщения команд, точек останова, блоков проверки, цепей, точек, подключения точек, направления диода и разрядов; модели наружу не возвращает | [Protocols](#protocols-and-file-formats) |
| `CommandMessageBuilder` | internal static builder | Ask.Protocol.Messages | содержит перенесённую из `ExecutorMessageBuilder` логику начала программы контроля, сообщений команд, точек останова и блоков проверки | [Protocols](#protocols-and-file-formats) |
| `CommandMessagePublisher` | internal static publisher | Ask.Protocol.Messages | передаёт сформированные сообщения команд в `IMessageOutputService` с настройками блока, паузы, пошагового режима и метаданными исходного вызова | [Protocols](#protocols-and-file-formats) |
| `MessagePublisher` | internal static publisher | Ask.Protocol.Messages | единообразно добавляет метаданные исходного вызова, при необходимости пишет сообщение в device log и передаёт его `IMessageOutputService`; категорийные publishers задают только свою политику | [Protocols](#protocols-and-file-formats) |
| `EquipmentMessages` | static facade | Ask.Protocol.Messages | публично формирует, логирует и выводит результаты операций оборудования | [Protocols](#protocols-and-file-formats) |
| `DeviceMessages` | static facade | Ask.Protocol.Messages | заменяет удалённый runtime `DeviceMessageBuilder`; формирует и публикует унифицированные результаты device-операций с деталями, статусом, отступом и step-checkpoint | [Protocols](#protocols-and-file-formats) |
| `EquipmentMessageBuilder` | internal static builder | Ask.Protocol.Messages | формирует результаты подключения, отключения, инициализации, настройки, сброса и заголовок самоконтроля оборудования | [Protocols](#protocols-and-file-formats) |
| `EquipmentMessagePublisher` | internal static publisher | Ask.Protocol.Messages | записывает сообщения оборудования в device log и передаёт их `IMessageOutputService` | [Protocols](#protocols-and-file-formats) |
| `SelfTestMessages` | static facade | Ask.Protocol.Messages | публикует этапы, команды пошагового режима, ошибки и результаты самоконтроля мультиметра, GPT, МКР, УКШ и модуля напряжения/тока; runtime SelfCheck-классы моделей экранного протокола не создают | [Equipment](#equipment-architecture) |
| `SelfTestMessageBuilder` | internal static builder | Ask.Protocol.Messages | формирует информационные, командные и результирующие сообщения самоконтроля, включая видимость измерений, Overload, погрешность и свойства итогового протокола | [Equipment](#equipment-architecture) |
| `SelfTestMessagePublisher` | internal static publisher | Ask.Protocol.Messages | передаёт сообщения самоконтроля общему `MessagePublisher` с признаками блока, паузы и проверки доступности вывода | [Equipment](#equipment-architecture) |
| `MeasurementMessages` | static facade | Ask.Protocol.Messages | формирует модели для накопления результатов и публикует начало измерения, этап измерений, ток утечки PI, качественный результат прочности изоляции с точками, эталонное значение, ошибки подключения точек, выдачу испытательного напряжения PI ACW/DCW, готовые сообщения измерений, итоговые и промежуточные результаты и погрешности; публикация требует явный `CheckType` | [Protocols](#protocols-and-file-formats) |
| `MeasurementMessageBuilder` | internal static builder | Ask.Protocol.Messages | формирует заголовки измерений, эталонные значения, ошибки подключения точек, переход к методу полного узла, единый формат диапазона, измеренное значение, погрешность, `ПРОБОЙ` и `Overload` | [Protocols](#protocols-and-file-formats) |
| `MeasurementFailureMessageBuilder` | internal static builder | Ask.Protocol.Messages | формирует описания брака для точек и разрядов узлового и группового методов | [Protocols](#protocols-and-file-formats) |
| `MeasurementLimitKind` | enum | Ask.Protocol.Messages | контракт из `Ask.Protocol.Messages/Models/`, задающий минимальный или максимальный предел при формировании описания брака | [Protocols](#protocols-and-file-formats) |
| `MeasurementMessagePublisher` | internal static publisher | Ask.Protocol.Messages | централизованно применяет видимость успешных результатов: `Metrology` выводится всегда, остальные типы учитывают `DeviceDisplayConfig`; опубликованные измерения записывает в device log и передаёт `IMessageOutputService` | [Protocols](#protocols-and-file-formats) |
| `MeasurementToleranceCalculator` | internal static helper | Ask.Engine | безопасно вызывает `MeasurementErrorDefaults.CalculateToleranceRange`, перехватывает структурированные метрологические ошибки и публикует их через `MetrologyMessages`; все production-вызовы расчёта допуска проходят через helper | [Metrology](#metrology-flow) |
| `MetrologyMessages` | static facade | Ask.Protocol.Messages | публикует сводку максимальной отрицательной и положительной погрешности режима и ошибки расчёта допустимого диапазона | [Protocols](#protocols-and-file-formats) |
| `MetrologyMessageBuilder` | internal static builder | Ask.Protocol.Messages | формирует заголовок сводки режима, сообщения о предельных погрешностях и сообщение об ошибке расчёта допуска | [Protocols](#protocols-and-file-formats) |
| `MetrologyMessagePublisher` | internal static publisher | Ask.Protocol.Messages | передаёт метрологические сводки в `IMessageOutputService` с метаданными исходного вызова | [Protocols](#protocols-and-file-formats) |
| `MeasurementResultEvaluator` | internal static evaluator | Ask.Engine | применяет Idle-симуляцию и проверяет измеренное значение по границам либо ожидаемой перегрузке до передачи результата в `MeasurementMessages` | [Execution Engine](#execution-engine) |
| `IMeasurementResultMessageExecutor` | internal interface | Ask.Engine | обязательный для измерительных command executor контракт проверки и публикации результата с возвратом логического вердикта алгоритму | [Execution Engine](#execution-engine) |
| `MeasurementResultMessageContext` | internal context | Ask.Engine | передаёт тип команды, диапазон, адресат измерения, режим сравнения, аппаратный override и хранит фактически опубликованное значение | [Execution Engine](#execution-engine) |
| `AlgorithmExecutionResult` | result container | Ask.Protocol.Messages | контракт из `Ask.Protocol.Messages/Models/`, хранящий накопленные ошибки и информационные `ShowMessageModel` алгоритма | [Execution Engine](#execution-engine) |
| `ProtocolModelExtensions` | static extensions | Ask.Protocol.Messages | расширение из namespace `Ask.Protocol.Messages.Extensions`, добавляющее единый `AlgorithmExecutionResult` в коллекции ошибок и информационных сообщений `ProtocolModel` | [Execution Engine](#execution-engine) |
| `DelayModel` | shared timing model | Ask.Core | хранит отображаемое наименование и продолжительность фиксированной задержки в миллисекундах; экземпляры группируются в `AppDelays` | [Protocols](#protocols-and-file-formats) |
| `AppDelays` | static timing catalog | Ask.Core | при первом обращении загружает `Settings/delaySettings.yaml` и предоставляет сгруппированные задержки ППУ и МКР | [Protocols](#protocols-and-file-formats) |
| `DelaySettingsFileService` | YAML configuration service | Ask.Core | читает `delaySettings.yaml`, а при отсутствии или пустом файле записывает дефолты 100/20/20 мс | [Configuration](#configuration) |
| `ModuleRelayControlDelays` | timing catalog | Ask.Core | задаёт загруженные из YAML модели задержек перед отправкой и после отправки команды МКР; пока не вызывается runtime-кодом | [Protocols](#protocols-and-file-formats) |
| `DelaySettingsControl` | privileged settings UI | UI | встроен в `SettingsProgrammControl`, показывает три отдельные числовые карточки и доступен только `Root`/`Administrator`; через `AppDelays.SaveAndApply` сохраняет YAML и немедленно обновляет значения текущего процесса | [UI Architecture](#ui-architecture) |
| `ExecutionMessages` | static facade | Ask.Protocol.Messages | проверяет видимость параметров выполнения и коммутации, публикует накопленные результаты проверки, ошибки, debug-сообщения, задержки из числовых параметров и `DelayModel`, этапы анализа цепей и локализации, границы этапов, инициализацию, настройку оборудования и коммутацию; сообщения `DelayModel` фильтруются `DeviceDisplayConfig.ShowDelayMessages`, но само ожидание сохраняется; формирует только накапливаемую ошибку локализации | [Protocols](#protocols-and-file-formats) |
| `ExecutionMessageBuilder` | internal static builder | Ask.Protocol.Messages | содержит заголовок накопленных результатов, ошибки и задержки выполнения, включая формат `<имя> <значение>мс` для `DelayModel`, сообщения подготовки, настройки и коммутации устройств, подключения диапазонов, сброса точек, этапов и запуска теста | [Protocols](#protocols-and-file-formats) |
| `ExecutionMessagePublisher` | internal static publisher | Ask.Protocol.Messages | передаёт сообщения этапов выполнения в `IMessageOutputService`, сохраняет признаки начала блока, обхода паузы/пошагового режима и метаданные исходного вызова | [Protocols](#protocols-and-file-formats) |
| `ValidationMessages` | static facade | Ask.Protocol.Messages | публикует ошибки полей ввода, поиска и конфигурации оборудования, зависимости самоконтроля, а также заголовок запуска и введённые параметры проверки | [Protocols](#protocols-and-file-formats) |
| `ValidationMessageBuilder` | internal static builder | Ask.Protocol.Messages | формирует ошибки данных, поиска и конфигурации оборудования, сообщения о зависимостях самоконтроля и представление введённых параметров запуска | [Protocols](#protocols-and-file-formats) |
| `ValidationMessagePublisher` | internal static publisher | Ask.Protocol.Messages | передаёт ошибки в `IMessageOutputService`, поддерживает обход паузы/пошагового режима и добавляет метаданные исходного вызова | [Protocols](#protocols-and-file-formats) |
| `RangeMessages` | static facade | Ask.Protocol.Messages | принимает `MeasurementRange` и типизированную единицу, публикует допустимый диапазон независимо от вызывающей подсистемы | [Protocols](#protocols-and-file-formats) |
| `RangeMessageBuilder` | internal static builder | Ask.Protocol.Messages | формирует единый текст допустимого диапазона значений | [Protocols](#protocols-and-file-formats) |
| `RangeMessagePublisher` | internal static publisher | Ask.Protocol.Messages | записывает сообщения о диапазонах в device log и передаёт их `IMessageOutputService` | [Protocols](#protocols-and-file-formats) |
| `ActionExecutor` | orchestrator | Ask.UI | run/pause/stop/finalize | [Execution Engine](#execution-engine) |
| `ExecutionFinalizer` | coordinator | Ask.UI | mandatory cleanup, reset, output and protocol completion | [Execution Engine](#execution-engine) |
| `ControlProgramCompletionMessageBuilder` | internal static builder | Ask.UI | обязательный финальный блок программы контроля с режимом и длительностью выполнения | [Protocols](#protocols-and-file-formats) |
| `CommandTranslationManager` | parser orchestrator | Ask.Engine | reflection parser/formatter pipeline | [Translation](#translation-and-command-language) |
| `IHasTime` | parser interface | Ask.Core | numeric time in seconds and separate source representation | [Command time contract](#command-time-contract) |
| `TimeManager` (parser helper) | parameter normalization | Ask.Engine | single milliseconds → seconds conversion, range and display selection; not the device timing manager | [Command time contract](#command-time-contract) |
| `ExplicitBusPointsValidator` | internal static validator | Ask.Engine | resolves logical РМ addresses to physical bus points from the VSH snapshot; validates СК/ВИ | [Explicit bus translation](#explicit-bus-translation) |
| `CommandExecutionManager` | orchestrator | Ask.Engine | sequential command execution | [Execution Engine](#execution-engine) |
| `ICommandExecutor` | interface | Ask.Engine | executable mnemonic contract | [Execution Engine](#execution-engine) |
| `CommandExecutorRegistry` | reflection registry | Ask.Engine | mnemonic→executor | [Execution Engine](#execution-engine) |
| `EquipmentService` | static coordinator | Ask.Engine | equipment validation/runtime selection, initializes used VSH groups while preserving the РМ measurement chassis | [Explicit bus execution](#explicit-bus-execution) |
| `RelayBusSelection` | execution state | Ask.Engine | validates translated and runtime VSH plans; preserves selected lines across point operations | [Explicit bus execution](#explicit-bus-execution) |
| `BaseMeasurement` | template base | Ask.Engine | metrology lifecycle | [Metrology](#metrology-and-hardware-tests) |
| `IDevice` | interface | Ask.Core | root device contract | [Equipment](#equipment-architecture) |
| `UdpProtocol` | transport | Ask.Device.Communication | persistent per-device UDP exchange, bounded `10055` send recovery and socket lifetime | [Equipment](#transport-details) |
| `HardwareWatchdogProtocol` | transport decorator | Ask.Device.Communication | 5-second outer hardware bound and disposal forwarding to the owned protocol | [Equipment](#transport-details) |
| `DeviceTransportException` | typed exception | Ask.Core | preserves a UDP/transport root exception for equipment retry and protocol output | [Error Handling](#equipment-error-flow) |
| `DeviceNoResponseException` | typed exception | Ask.Core | separates missing replies from defects, retains device identity/command/timeout; `MessageType.NoResponse` and `TestError.IsNoResponse` preserve the distinction in UI and storage | [No response](#отсутствие-ответа-устройства) |
| `IUserInteractionService` | interface | Ask.Core | Engine↔UI interaction | [Shared Contracts](#shared-contracts-and-dto) |
| `UserActionHelper` | static coordinator | Ask.Core | typed equipment retry/continue/finish loop | [Error Handling](#equipment-error-flow) |
| `DeviceResetService` | static coordinator | Ask.Core | sequential addressed reset of devices used by a test | [Execution Engine](#addressed-reset-of-test-equipment) |
| `EquipmentUsageTracker` | async execution context | Ask.Core | execution-scoped registration of actually addressed devices | [Execution Engine](#addressed-reset-of-test-equipment) |
| `EquipmentUsageSession` | execution state | Ask.Core | ordered unique snapshot of equipment used by one run | [Execution Engine](#addressed-reset-of-test-equipment) |
| `EquipmentTrackingConnectable` | decorator | Ask.Device.Application | registers device usage before connection lifecycle operations | [Execution Engine](#addressed-reset-of-test-equipment) |
| `InitialDeviceSoundConfigurator` | internal lifecycle helper | Ask.Device.Runtime | однократно отключает звуковую сигнализацию GPT/мультиметра после первой успешной инициализации и сохраняет Real/Idle-маршрутизацию | [Equipment](#equipment-architecture) |
| `EquipmentExecutionContext` | async context | Ask.Core | suppresses interactive retry during mandatory finalization | [Error Handling](#equipment-error-flow) |
| `ExecutionConfig` | static config | Ask.Core | execution/idle state | [Configuration](#configuration) |
| `TypeErroneousMeasurement` | enum | Ask.Core | persisted None/Rnd/Low/High mode for Idle measurement errors | [Real / Idle](#real--idle) |
| `IdleMeasurementErrorSimulator` | static value service | Ask.Core | generates values strictly below/above the configured measurement range according to `TypeErroneousMeasurement` | [Real / Idle](#real--idle) |
| `MeasurementTestData` | static snapshot store | Ask.Core | атомарно хранит последние проверенные значения метрологических и модульных полей ввода; обновляется валидаторами и читается `InputField` | [Error Handling](#input-field-validation) |
| `RoleAuthorizationConfig` | static session state | Ask.Core | current successfully authenticated role | [Authentication/Debug](#authentication-and-debug-access-flow) |
| `DebugAccessConfig` | derived access state | Ask.Core | central root-only Debug availability and change notification | [Authentication/Debug](#authentication-and-debug-access-flow) |
| `IdleHardwareErrorSimulator` | static decision service | Ask.Core | deterministic hardware failure for non-measurement Idle calls, gated by the passed `IDevice` flag | [Real / Idle](#real--idle) |
| `EventAggregator` | event bus | Ask.Core | in-process publish/subscribe | [Events](#events-and-callbacks) |
| `ApplicationBuildInfo` | runtime build descriptor | Ask.Core | читает встроенную версию/revision и идентифицирует запущенный EXE | [Support](#support-and-diagnostics) |
| `DeviceApplicationComposer` | composer | Ask.Device.Application | replaces raw managers with adapters | [Equipment](#adapters-and-error-boundary) |
| `DeviceProtocolEmulator` | public static factory | Ask.Device.Emulator | returns Real/Idle-selecting protocols for chassis and МКР | [Equipment](#real--idle) |
| `ChassisQueryExecutor` | runtime helper | Ask.Device.Runtime | routes and logs chassis commands through the real protocol or emulator | [Equipment](#real--idle) |
| `ModuleRelayControlQueryExecutor` | runtime helper | Ask.Device.Runtime | routes and logs МКР commands through the real protocol or emulator | [Equipment](#real--idle) |
| `AdapterMeasurementExecutor` | helper | Ask.Device.Application | measured operation retry/logging | [Error Handling](#equipment-error-flow) |
| `ModuleRelayControl` | device | Ask.Device.Runtime | МКР implementation | [Equipment](#device-matrix) |
| `DeviceBusCommutation` | device | Ask.Device.Runtime | switching device implementation | [Equipment](#device-matrix) |
| `DeviceBusCommutationQueryExecutor` | runtime helper | Ask.Device.Runtime | routes and logs УКШ commands through the real protocol or Idle emulator | [Equipment](#real--idle) |
| `DeviceBusCommutationResponseProcessor` | response facade | Ask.Device.ResponseProcessor | validates УКШ JSON/numeric firmware responses and publishes operation/connection/reset results | [Equipment](#real--idle) |
| `DeviceBusCommutationMessages` | message facade | Ask.Device.ResponseProcessor | centralizes protocol messages emitted by УКШ self-check flows | [Equipment](#real--idle) |
| `MultimeterResponseProcessor` | response facade | Ask.Device.ResponseProcessor | централизованно разбирает идентификацию, режим, измерения, прозвонку и системные ошибки Keysight/В7-78/3 | [Equipment](#equipment-architecture) |
| `MultimeterMessages` | message facade | Ask.Device.ResponseProcessor | централизует публикацию рабочих сообщений и результатов самоконтроля мультиметров через Ask.Protocol.Messages; для self-test-сообщений отключает `isBlockStart`, чтобы UI не создавал сворачиваемые блоки | [Equipment](#equipment-architecture) |
| `BreakdownMeasurementStatus` | enum | Ask.Core | задаёт допустимые статусы ответа ППУ: `Test`, `Fail`, `Pass` | [Shared Contracts](#shared-contracts-and-dto) |
| `BreakdownMeasurementResponse` | shared response DTO | Ask.Core | хранит типизированный статус, измеренное значение и единицу составного ответа ППУ для ACW/DCW/IR | [Shared Contracts](#shared-contracts-and-dto) |
| `BreakdownTesterResponseProcessor` | response facade | Ask.Device.ResponseProcessor | централизованно проверяет идентификацию, режимы, состояния, числовые параметры и измерительные ответы GPT-79904; возвращает общий `BreakdownMeasurementResponse` | [Equipment](#equipment-architecture) |
| `BreakdownTesterMessages` | message facade | Ask.Device.ResponseProcessor | маршрутизирует рабочие сообщения и результаты самоконтроля GPT через Ask.Protocol.Messages | [Equipment](#equipment-architecture) |
| `MultimeterEmulatorProtocol` | Idle protocol | Ask.Device.Emulator | returns SCPI responses for Keysight/B7-78/3; selected by `DeviceProtocolEmulator.QueryMultimeterAsync` | [Equipment](#device-matrix) |
| `BreakdownTesterCommandProtocol` | Real/Idle protocol router | Ask.Device.Emulator | logs every GPT79904 command/response and selects COM or Idle protocol | [Equipment](#device-matrix) |
| `BreakdownTesterEmulatorProtocol` | stateful Idle protocol | Ask.Device.Emulator | emulates GPT79904 SCPI identification, configuration, test state and measurement responses | [Equipment](#device-matrix) |
| `KeysightDevice` | device | Ask.Device.Runtime | TCP multimeter | [Equipment](#device-matrix) |
| `MultimeterB7783` | device | Ask.Device.Runtime | USB multimeter | [Equipment](#device-matrix) |
| `GPT79904` | device | Ask.Device.Runtime | COM breakdown tester | [Equipment](#device-matrix) |
| `DeviceRuntime` | static facade | Ask.DataBase.Engine | shared runtime device engine entry | [Database](#database-architecture) |
| `DeviceEngine` | service/cache | Ask.DataBase.Engine | DTO queries and runtime identity | [Device persistence](#equipment-resolution-and-device-persistence) |
| `DeviceFactory` | reflection factory | Ask.DataBase.Engine | `DeviceClass`→runtime type | [Device persistence](#device-materialization-flow) |
| `AppDbContext` | EF DbContext | Ask.DataBase.Provider | SQLite model | [Database](#database-architecture) |
| `DatabaseInitializationService` | initializer | Ask.DataBase.Provider | integrity, schema and seed | [Database](#database-architecture) |
| `CrashPackageService` | service | Ask.Diagnostics | diagnostic package collection | [Support](#support-and-diagnostics) |
| `IExceptionDiagnosticReporter` | interface | Ask.Diagnostics | automatic and awaited exception reporting with duplicate suppression | [Support](#support-and-diagnostics) |
| `CrashReportArtifactCollector` | collector | Ask.Diagnostics | contextual JSON/text files supplied by an error source | [Support](#support-and-diagnostics) |
| `HelpServer` | hosted service facade | Ask.Support | local documentation server | [Support](#support-and-diagnostics) |
| `HelpBrowserWindow` | WPF/WebView2 window | Ask.Support | тематический caption, browser lifecycle, навигация и bridge темы HTML → WPF | [Support](#support-and-diagnostics) |

## Maintenance Checklist

После архитектурно значимой задачи:

1. Сверить затронутый раздел с production-кодом.
2. Обновить Quick Navigation, если изменилась точка входа.
3. Обновить project tree при изменении `.csproj`.
4. Обновить DI table при изменении registrations/lifetimes.
5. Обновить call chain, Real/Idle, error/event/background flow по факту.
6. Проверить относительные paths и внутренние anchors.
7. Не переписывать незатронутые разделы.

### Рамки результатов поиска

`TextSearchManager.GoToOccurrence` сохраняет все совпадения текущего документа
через `TextMarkerService.AddSearchMarker`; только выбранное получает фон с alpha=128.
FindAllAsync добавляет рамки в документы выбранной области; выбор строки результатов
сохраняет рамки совпадений документа. Реализации маркеров есть в
`UI/Controls/TextEditorControl/ITextMarker.cs` и
`UI/Controls/TextEditorControl/ITextMarker.cs` (основной редактор) и зеркальная реализация
`Ask.UI/Controls/TextEditorControl/TextMarkerService.cs`: поисковые маркеры рисуются
скруглённой рамкой из ресурса VioletColorSolidColorBrush (#9184EE); активное совпадение
дополнительно получает заливку alpha=128, размер текста +2 DIP и жирное начертание.
При переходе стиль снимается с предыдущего совпадения и применяется к новому.
Обычные и стилевые маркеры сохраняют прежнее поведение.
В сравнении `DiffTextHighlight` сохраняет исходные цвета Run, добавляет активному
фону alpha=128 и рисует рамки через внутренний SearchOutline (Adorner).
Слой учитывает переносы и удаляется при Unloaded виртуализированной строки;
посимвольные различия сохраняются. Рамки не меняют метрики текста.

Заменённые фрагменты получают отдельные маркеры `AddReplacementMarker` с зелёной
рамкой и полупрозрачной заливкой того же цвета (alpha=128, около 50%;
`SearchReplacementBrush`, fallback #59C770); текст заменённого фрагмента увеличивается
на 2 DIP и становится жирным. `TextSearchManager.ReplaceCachedMatch`
(и legacy `TextReplacementManager`) добавляет их после замены; TextSegmentCollection
отслеживает смещения при следующих
редактированиях. Поисковая очистка использует `ClearAllMarkers(preserveReplacements: true)`:
смена запроса, области и навигация сохраняют историю замен. При `SearchPanelWindow.Closed`
отдельный callback `ClearReplacementHighlights` очищает её во всех контейнерах
редактора/транслятора. Пустая замена не создаёт рамку, поскольку текст удалён.

При наведении на рамку замены `Ask.UI/Shared/Search/ReplacementReviewMenu.cs`
открывает компактное тематическое меню «Подтвердить» / «Отменить»: ширина по содержимому (минимум 100 DIP), собственный шаблон пунктов без колонок иконок/горячих клавиш, пункты по 22 DIP, шрифт Segoe UI 12 DIP обычного начертания, независимо от размера шрифта редактора. Подтверждение
удаляет рамку, отмена восстанавливает сохранённый исходный текст только этого
фрагмента по актуальному TextSegment, затем также удаляет рамку. Общий Undo
не используется. Отмена доступна, пока текст фрагмента совпадает с результатом
замены и редактор допускает изменение. Очистка истории, смена документа и Unloaded
закрывают меню; обычное закрытие меню без выбора сохраняет рамку.

Оптимизированные `TextMarkerService.SetSearchMarkers` переиспользуют сегменты
неизменённого снимка и меняют только активный маркер. Draw получает через
TextSegmentCollection.FindOverlappingSegments только видимую область и создаёт
общие frozen pens/brushes на проход, а не на каждое совпадение. История замен
не пересоздаётся; добавление рамки замены ищет только пересекающиеся сегменты.
