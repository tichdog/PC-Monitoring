using Microsoft.Win32;
using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using LiteMonitor.src.Core;
using Debug = System.Diagnostics.Debug;
using LiteMonitor;

namespace LiteMonitor.src.SystemServices
{
    public class DriverInstaller
    {
        private static readonly Version RequiredPawnIOVersion = new Version(2, 2, 0, 0);
        private static readonly Version SafeInPlaceUpgradeVersion = new Version(2, 1, 0, 0);
        private const int ErrorAlreadyExists = 183;
        private const int ErrorSuccessRebootRequired = 3010;
        private const int ErrorServiceMarkedForDelete = 1072;

        private readonly Settings _cfg;
        private readonly Action? _onReloadRequired;
        private readonly Action? _onPrepareDriverInstall;
        private bool _shouldExitAfterDriverOperation;

        // Загрузка компонента с репозитория форка
        private readonly string[] _driverPackageUrls = new[]
        {
            "https://raw.githubusercontent.com/tichdog/LiteMonitorRu/master/resources/assets/driver.zip"
        };

        // Загрузка компонента PresentMon (FPS) с репозитория форка
        private readonly string[] _presentMonUrls = new[]
        {
            "https://raw.githubusercontent.com/tichdog/LiteMonitorRu/master/resources/assets/LiteMonitorFPS.exe"
        };


        private static Task<bool>? _activeDownloadTask;
        private static readonly SemaphoreSlim _downloadLock = new SemaphoreSlim(1, 1);
        private static bool _pawnIORestartRequiredThisSession;
        private static bool _startupPawnIOCheckCompletedThisSession;
        private static bool _startupPawnIOCheckSawPendingDriver;
        private static bool _runtimeLegacyPawnIOPromptShown;

        public DriverInstaller(Settings cfg, Action? onReloadRequired, Action? onPrepareDriverInstall)
        {
            _cfg = cfg;
            _onReloadRequired = onReloadRequired;
            _onPrepareDriverInstall = onPrepareDriverInstall;
        }

        public static bool CheckPawnIOBeforeHardware(Settings cfg)
        {
            PrepareLanguageForDialog(cfg);
            var installer = new DriverInstaller(cfg, null, null);

            try
            {
                return installer.CheckPawnIOBeforeHardwareAsync().GetAwaiter().GetResult();
            }
            finally
            {
                _startupPawnIOCheckCompletedThisSession = true;
            }
        }

        private static void PrepareLanguageForDialog(Settings cfg)
        {
            if (string.IsNullOrEmpty(cfg.Language))
            {
                string sysLang = System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.ToLower();
                string langPath = Path.Combine(AppContext.BaseDirectory, "resources/lang", $"{sysLang}.json");
                cfg.Language = File.Exists(langPath) ? sysLang : "ru";
            }

            string currentLangPath = Path.Combine(AppContext.BaseDirectory, "resources/lang", $"{cfg.Language}.json");
            if (!File.Exists(currentLangPath)) cfg.Language = "ru";

            LanguageManager.Load(cfg.Language);
            cfg.SyncToLanguage();
        }

        private async Task<bool> CheckPawnIOBeforeHardwareAsync()
        {
            var pawnIOCheck = CheckPawnIORequirement();
            _startupPawnIOCheckSawPendingDriver = pawnIOCheck.NeedsInstall;
            if (!pawnIOCheck.NeedsInstall) return true;

            await InstallDriverPackage(needFPS: false, pawnIOCheck, DriverInstallMode.StartupBeforeHardware).ConfigureAwait(false);
            return !_shouldExitAfterDriverOperation;
        }

        // ================================================================

        // ================================================================
        public async Task SmartCheckDriver()
        {
            await EnsureComponents(forceFpsCheck: false);
        }

        /// <summary>

        /// </summary>
        private async Task<bool> EnsureComponents(bool forceFpsCheck)
        {
            await _downloadLock.WaitAsync();
            try
            {
                if (_activeDownloadTask != null && !_activeDownloadTask.IsCompleted)
                {
                    return await _activeDownloadTask;
                }

                var pawnIOCheck = CheckPawnIORequirement();
                string fpsPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "resources", "LiteMonitorFPS.exe");
                bool isFpsEnabled = _cfg.IsAnyEnabled("FPS");
                bool isFpsValid = IsValidExecutable(fpsPath);


                bool needFPS = forceFpsCheck || (isFpsEnabled && !isFpsValid);

                if (pawnIOCheck.NeedsInstall && _startupPawnIOCheckSawPendingDriver)
                {
                    if (needFPS && !isFpsValid)
                    {
                        _activeDownloadTask = InstallFpsComponent();
                        return await _activeDownloadTask;
                    }

                    return false;
                }

                bool blockRuntimePawnIO = IsLegacyPawnIOUpgrade(pawnIOCheck);
                if (blockRuntimePawnIO && _startupPawnIOCheckCompletedThisSession)
                {
                    if (!_runtimeLegacyPawnIOPromptShown && !_startupPawnIOCheckSawPendingDriver)
                    {
                        _runtimeLegacyPawnIOPromptShown = true;
                        ShowMessageBox("Обнаружен устаревший драйвер PawnIO. LiteMonitor не будет удалять драйвер во время работы.\nПерезапустите LiteMonitor, чтобы обновление драйвера выполнилось при запуске.",
                            "Требуется перезапуск LiteMonitor",
                            MessageBoxIcon.Information);
                    }

                    if (needFPS && !isFpsValid)
                    {
                        _activeDownloadTask = InstallFpsComponent();
                        return await _activeDownloadTask;
                    }

                    return false;
                }

                if (pawnIOCheck.NeedsInstall && _pawnIORestartRequiredThisSession)
                    return false;

                if (pawnIOCheck.NeedsInstall || (needFPS && !isFpsValid))
                {
                    _activeDownloadTask = pawnIOCheck.NeedsInstall
                        ? InstallDriverPackage(needFPS, pawnIOCheck, DriverInstallMode.Runtime)
                        : InstallFpsComponent();

                    return await _activeDownloadTask;
                }

                return true;
            }
            finally
            {
                _downloadLock.Release();
            }
        }

        // ================================================================

        // ================================================================
        public async Task<bool> CheckAndDownloadPresentMon(bool silent = false)
        {
            return await EnsureComponents(forceFpsCheck: true);
        }

        // ----------------------------------------------------------------

        // ----------------------------------------------------------------

        /// <summary>

        /// </summary>
        private async Task<bool> InstallFpsComponent()
        {
            string targetPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "resources", "LiteMonitorFPS.exe");

            var context = new DownloadContext
            {
                Title = "Отсутствует компонент FPS",
                Description = "Обнаружено отсутствие компонента мониторинга FPS.\nLiteMonitor требуется загрузить дополнительный компонент для отображения FPS.\nНажмите «Установить», чтобы продолжить.",
                Urls = _presentMonUrls,
                SavePath = targetPath,
                VersionLabel = "Установить компонент FPS"
            };

            if (!await ShowDownloadDialog(context)) return false;


            if (!IsValidExecutable(targetPath))
            {
                try { File.Delete(targetPath); } catch { }
                ShowMessageBox("Проверка загруженного файла не пройдена (неверный размер или формат). Возможно, источник загрузки недоступен.",
                               "Ошибка проверки", MessageBoxIcon.Error);
                return false;
            }

            return true;
        }

        /// <summary>

        /// </summary>
        private async Task<bool> InstallDriverPackage(bool needFPS, PawnIOCheckResult pawnIOCheck, DriverInstallMode mode)
        {
            string tempZip = Path.Combine(Path.GetTempPath(), $"LiteMonitor_Drivers_{Guid.NewGuid()}.zip");
            string targetDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "resources");

            try
            {

                var context = new DownloadContext
                {
                    Title = GetPawnIODialogTitle(pawnIOCheck),
                    Description = GetPawnIODialogDescription(pawnIOCheck),
                    Urls = _driverPackageUrls,
                    SavePath = tempZip,
                    VersionLabel = GetPawnIOVersionLabel(pawnIOCheck)
                };

                if (!await ShowDownloadDialog(context)) return false;


                if (!ExtractZipPackage(tempZip, targetDir)) return false;


                return await ProcessPawnIOInstallation(targetDir, pawnIOCheck, mode);
            }
            finally
            {
                try { if (File.Exists(tempZip)) File.Delete(tempZip); } catch { }
            }
        }

        // ----------------------------------------------------------------

        // ----------------------------------------------------------------

        private bool ExtractZipPackage(string zipPath, string targetDir)
        {
            try
            {
                if (!Directory.Exists(targetDir)) Directory.CreateDirectory(targetDir);

                using (ZipArchive archive = ZipFile.OpenRead(zipPath))
                {
                    foreach (ZipArchiveEntry entry in archive.Entries)
                    {
                        string destPath = Path.Combine(targetDir, entry.FullName);


                        if (entry.Name.Equals("LiteMonitorFPS.exe", StringComparison.OrdinalIgnoreCase) && IsValidExecutable(destPath))
                        {
                            Debug.WriteLine($"[Installer] пропуск {entry.Name} (файл существует и корректен)");
                            continue;
                        }


                        string? entryDir = Path.GetDirectoryName(destPath);
                        if (!string.IsNullOrEmpty(entryDir) && !Directory.Exists(entryDir))
                            Directory.CreateDirectory(entryDir);

                        try
                        {
                            entry.ExtractToFile(destPath, true);
                        }
                        catch (IOException) when (entry.Name.Equals("LiteMonitorFPS.exe", StringComparison.OrdinalIgnoreCase))
                        {

                            Debug.WriteLine($"[Installer] не удалось заменить {entry.Name} (файл заблокирован). Оставлена текущая версия.");
                        }
                    }
                }
                return true;
            }
            catch (Exception ex)
            {
                ShowMessageBox($"Не удалось распаковать пакет драйверов: {ex.Message}",
                               "Ошибка распаковки", MessageBoxIcon.Error);
                return false;
            }
        }

        private async Task<bool> ProcessPawnIOInstallation(string searchDir, PawnIOCheckResult pawnIOCheck, DriverInstallMode mode)
        {

            string[] possibleNames = { "PawnIO_setup.exe", "pawnio.exe", "PawnIO.exe" };
            string setupPath = "";
            foreach(var name in possibleNames)
            {
                 string p = Path.Combine(searchDir, name);
                 if(File.Exists(p)) { setupPath = p; break; }
            }

            if (string.IsNullOrEmpty(setupPath)) return false;


            if (!IsValidExecutable(setupPath))
            {
                ShowMessageBox("Проверка установщика PawnIO не пройдена (файл повреждён).",
                               "Ошибка проверки", MessageBoxIcon.Error);
                try { File.Delete(setupPath); } catch { }
                return false;
            }

            bool isLegacyUpgrade = IsLegacyPawnIOUpgrade(pawnIOCheck);
            bool legacyUninstalled = false;

            if (isLegacyUpgrade)
            {
                if (mode != DriverInstallMode.StartupBeforeHardware)
                {
                    Debug.WriteLine("[Installer] во время работы обнаружен старый PawnIO, удаление и обновление пропущены.");
                    return false;
                }

                DriverOperationResult uninstallResult = await PrepareLegacyPawnIOUpgrade(pawnIOCheck).ConfigureAwait(false);
                if (uninstallResult == DriverOperationResult.RestartRequired ||
                    uninstallResult == DriverOperationResult.ServiceMarkedForDelete)
                {
                    _pawnIORestartRequiredThisSession = true;
                    _shouldExitAfterDriverOperation = true;
                    try { File.Delete(setupPath); } catch { }
                    ShowPawnIORestartRequiredMessage("Начато удаление старого драйвера PawnIO, но для установки нового драйвера требуется перезагрузка Windows.");
                    return false;
                }

                if (uninstallResult != DriverOperationResult.Success)
                {
                    ShowMessageBox("Не удалось автоматически удалить старый драйвер PawnIO, установка нового драйвера не продолжена.\nПерезагрузите компьютер и снова откройте LiteMonitor.",
                        "Ошибка обновления драйвера",
                        MessageBoxIcon.Warning);
                    return false;
                }

                legacyUninstalled = true;
                await Task.Delay(1500).ConfigureAwait(false);
            }
            else if (mode == DriverInstallMode.Runtime)
            {

                _onPrepareDriverInstall?.Invoke();
                await Task.Delay(1000).ConfigureAwait(false);
            }


            DriverOperationResult installResult = await RunPawnIOInstaller(setupPath, silent: true);

            if (installResult == DriverOperationResult.RestartRequired)
            {
                _pawnIORestartRequiredThisSession = true;
                if (mode == DriverInstallMode.StartupBeforeHardware)
                    _shouldExitAfterDriverOperation = true;
                try { File.Delete(setupPath); } catch { }
                ShowPawnIORestartRequiredMessage("Обновление драйвера PawnIO завершено, но изменения вступят в силу после перезагрузки Windows.");
                return true;
            }

            if (installResult == DriverOperationResult.ServiceMarkedForDelete)
            {
                _pawnIORestartRequiredThisSession = true;
                if (mode == DriverInstallMode.StartupBeforeHardware)
                    _shouldExitAfterDriverOperation = true;
                ShowPawnIORestartRequiredMessage("??????? PawnIO ??????? ?????????? ??????????? ??????????. ??? ????????? ?????? ???????? ????????? ???????????? Windows.");
                return false;
            }

            if (installResult == DriverOperationResult.AlreadyExists)
            {
                if (legacyUninstalled || mode == DriverInstallMode.StartupBeforeHardware)
                {
                    _pawnIORestartRequiredThisSession = true;
                    _shouldExitAfterDriverOperation = true;
                    ShowPawnIORestartRequiredMessage("Windows всё ещё удерживает старый драйвер PawnIO, поэтому новый драйвер пока невозможно установить.");
                }
                else
                {
                    ShowMessageBox("Обнаружен старый драйвер PawnIO, его нельзя обновить во время работы LiteMonitor.\nПерезапустите LiteMonitor, чтобы драйвер обновился до запуска мониторинга.",
                        "Требуется перезапуск LiteMonitor",
                        MessageBoxIcon.Warning);
                }

                return false;
            }

            if (installResult == DriverOperationResult.Failed)
            {
                if (legacyUninstalled)
                {
                    _shouldExitAfterDriverOperation = true;
                    ShowMessageBox("Старый драйвер PawnIO удалён, но установка нового драйвера не удалась.\nПерезагрузите компьютер и снова откройте LiteMonitor.",
                        "Обновление драйвера не завершено",
                        MessageBoxIcon.Warning);
                    return false;
                }


                string msg = "Не удалось автоматически установить драйвер PawnIO.\nЗапустить ручную установку сейчас?";

                if (MessageBox.Show(msg, "Требуется помощь", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                {
                    DriverOperationResult manualResult = await RunPawnIOInstaller(setupPath, silent: false);

                    if (manualResult == DriverOperationResult.RestartRequired)
                    {
                        _pawnIORestartRequiredThisSession = true;
                        if (mode == DriverInstallMode.StartupBeforeHardware)
                            _shouldExitAfterDriverOperation = true;
                        try { File.Delete(setupPath); } catch { }
                        ShowPawnIORestartRequiredMessage("Установка драйвера PawnIO завершена, но изменения вступят в силу после перезагрузки Windows.");
                        return true;
                    }

                    if (manualResult == DriverOperationResult.ServiceMarkedForDelete)
                    {
                        _pawnIORestartRequiredThisSession = true;
                        if (mode == DriverInstallMode.StartupBeforeHardware)
                            _shouldExitAfterDriverOperation = true;
                        ShowPawnIORestartRequiredMessage("??????? PawnIO ??????? ?????????? ??????????? ??????????. ??? ????????? ?????? ???????? ????????? ???????????? Windows.");
                        return false;
                    }

                    if (manualResult == DriverOperationResult.Success || IsPawnIOReadyAfterInstall())
                    {
                        ShowMessageBox("Драйвер PawnIO установлен. Перезапустите программу.",
                                       "Успешно", MessageBoxIcon.Information);
                        try { File.Delete(setupPath); } catch { }
                        _onReloadRequired?.Invoke();
                        return true;
                    }
                    else
                    {
                        ShowMessageBox("Установка драйвера не обнаружена. Попробуйте перезапустить.",
                                       "Не завершено", MessageBoxIcon.Warning);
                    }
                }

                _onReloadRequired?.Invoke();
                return false;
            }
            else
            {

                try { File.Delete(setupPath); } catch { }
                ShowMessageBox("Драйвер PawnIO успешно установлен!\nВскоре мониторинг температуры CPU и другие данные восстановятся автоматически.",
                               "Успешно", MessageBoxIcon.Information);
                _onReloadRequired?.Invoke();
                return true;
            }
        }

        private bool IsPawnIORequiredByConfig()
        {
            return _cfg.IsAnyEnabled("CPU");
        }

        private bool IsLegacyPawnIOUpgrade(PawnIOCheckResult pawnIOCheck)
        {
            return pawnIOCheck.Status == PawnIOCheckStatus.Outdated &&
                   pawnIOCheck.Installation.Version != null &&
                   pawnIOCheck.Installation.Version < SafeInPlaceUpgradeVersion;
        }

        private PawnIOCheckResult CheckPawnIORequirement()
        {
            var info = GetPawnIOInstallationInfo();
            if (!IsPawnIORequiredByConfig())
                return new PawnIOCheckResult(PawnIOCheckStatus.NotRequired, info);

            if (!info.Installed)
                return new PawnIOCheckResult(PawnIOCheckStatus.Missing, info);

            if (info.Version != null && info.Version < RequiredPawnIOVersion)
                return new PawnIOCheckResult(PawnIOCheckStatus.Outdated, info);

            return new PawnIOCheckResult(PawnIOCheckStatus.Ready, info);
        }

        private PawnIOInstallationInfo GetPawnIOInstallationInfo()
        {
            bool installed = false;
            string? firstVersionText = null;

            try
            {
                string keyPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\PawnIO";
                foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
                {
                    using var key = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view).OpenSubKey(keyPath);
                    if (key == null) continue;

                    installed = true;
                    string? versionText = key.GetValue("DisplayVersion") as string;
                    string? quietUninstall = key.GetValue("QuietUninstallString") as string;
                    string? uninstall = key.GetValue("UninstallString") as string;
                    if (string.IsNullOrWhiteSpace(firstVersionText)) firstVersionText = versionText;

                    if (TryParseVersion(versionText, out var version))
                        return new PawnIOInstallationInfo(true, version, versionText, quietUninstall, uninstall);
                }
            }
            catch { }

            return new PawnIOInstallationInfo(installed, null, firstVersionText, null, null);
        }

        private bool IsPawnIOReadyAfterInstall()
        {
            var info = GetPawnIOInstallationInfo();
            if (!info.Installed) return false;


            return info.Version == null || info.Version >= RequiredPawnIOVersion;
        }

        private bool TryParseVersion(string? versionText, out Version? version)
        {
            version = null;
            if (string.IsNullOrWhiteSpace(versionText)) return false;
            return Version.TryParse(versionText.Trim(), out version);
        }

        private async Task<DriverOperationResult> PrepareLegacyPawnIOUpgrade(PawnIOCheckResult pawnIOCheck)
        {
            string? uninstallCommand = pawnIOCheck.Installation.QuietUninstallString ?? pawnIOCheck.Installation.UninstallString;
            if (string.IsNullOrWhiteSpace(uninstallCommand)) return DriverOperationResult.Failed;

            return await RunPawnIOUninstaller(uninstallCommand).ConfigureAwait(false);
        }

        private async Task<DriverOperationResult> RunPawnIOUninstaller(string commandLine)
        {
            if (!TrySplitCommandLine(commandLine, out string fileName, out string arguments))
                return DriverOperationResult.Failed;

            if (!arguments.Contains("-silent", StringComparison.OrdinalIgnoreCase))
                arguments = string.IsNullOrWhiteSpace(arguments) ? "-silent" : $"{arguments} -silent";

            return await RunPawnIOProcess(fileName, arguments, silent: true, checkReadyAfterExit: false).ConfigureAwait(false);
        }

        private static bool TrySplitCommandLine(string commandLine, out string fileName, out string arguments)
        {
            fileName = "";
            arguments = "";
            commandLine = commandLine.Trim();
            if (string.IsNullOrWhiteSpace(commandLine)) return false;

            if (commandLine[0] == '"')
            {
                int endQuote = commandLine.IndexOf('"', 1);
                if (endQuote <= 1) return false;

                fileName = commandLine.Substring(1, endQuote - 1);
                arguments = commandLine.Substring(endQuote + 1).Trim();
                return !string.IsNullOrWhiteSpace(fileName);
            }

            int firstSpace = commandLine.IndexOf(' ');
            if (firstSpace < 0)
            {
                fileName = commandLine;
                return true;
            }

            fileName = commandLine.Substring(0, firstSpace);
            arguments = commandLine.Substring(firstSpace + 1).Trim();
            return !string.IsNullOrWhiteSpace(fileName);
        }

        private string GetPawnIODialogTitle(PawnIOCheckResult check)
        {
            if (check.Status == PawnIOCheckStatus.Outdated)
                return "Доступно обновление драйвера PawnIO";

            return "Отсутствует драйвер PawnIO";
        }

        private string GetPawnIODialogDescription(PawnIOCheckResult check)
        {
            if (check.Status == PawnIOCheckStatus.Outdated)
            {
                string currentVersion = GetInstalledPawnIOVersionText(check);
                return $"Текущая версия драйвера PawnIO: {currentVersion}. Рекомендуется обновить до {RequiredPawnIOVersion}.\nСтарый драйвер может вызывать некорректные показания температуры, частоты и энергопотребления CPU.\nНажмите «Установить», чтобы обновить (около 3 МБ).\n\nПосле установки мониторинг CPU восстановится автоматически.";
            }

            return "Для мониторинга температуры, частоты и энергопотребления CPU LiteMonitor необходимо установить драйвер PawnIO.\nНажмите «Установить», чтобы загрузить и установить его (около 3 МБ).\n\nПосле установки мониторинг CPU восстановится автоматически.";
        }

        private string GetPawnIOVersionLabel(PawnIOCheckResult check)
        {
            if (check.Status == PawnIOCheckStatus.Outdated)
                return $"Обновить драйвер PawnIO до {RequiredPawnIOVersion}";

            return "Установить драйвер PawnIO";
        }

        private string GetInstalledPawnIOVersionText(PawnIOCheckResult check)
        {
            if (!string.IsNullOrWhiteSpace(check.Installation.VersionText)) return check.Installation.VersionText!;
            if (check.Installation.Version != null) return check.Installation.Version.ToString();
            return "Неизвестно";
        }

        private bool IsValidExecutable(string path)
        {
            if (!File.Exists(path)) return false;
            try
            {
                var info = new FileInfo(path);
                if (info.Length < 300 * 1024) return false;


                using var fs = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                if (fs.Length < 64) return false;
                var buffer = new byte[2];
                fs.Read(buffer, 0, 2);
                return buffer[0] == 0x4D && buffer[1] == 0x5A;
            }
            catch { return false; }
        }

        private async Task<DriverOperationResult> RunPawnIOInstaller(string installerPath, bool silent = true)
        {
            string arguments = silent ? "-install -silent" : "";
            return await RunPawnIOProcess(installerPath, arguments, silent, checkReadyAfterExit: true);
        }

        private async Task<DriverOperationResult> RunPawnIOProcess(string fileName, string arguments, bool silent, bool checkReadyAfterExit)
        {
            int maxRetries = 3;
            for (int i = 0; i < maxRetries; i++)
            {
                try
                {
                    var psi = new ProcessStartInfo
                    {
                        FileName = fileName,
                        Arguments = arguments,
                        UseShellExecute = true,
                        Verb = "runas",
                        WindowStyle = silent ? ProcessWindowStyle.Hidden : ProcessWindowStyle.Normal
                    };

                    var proc = Process.Start(psi);
                    if (proc != null)
                    {
                        await proc.WaitForExitAsync();
                        Debug.WriteLine($"[Installer] {Path.GetFileName(fileName)} код выхода: {proc.ExitCode}");

                        if (silent && proc.ExitCode == ErrorAlreadyExists)
                            return DriverOperationResult.AlreadyExists;

                        if (silent && proc.ExitCode == ErrorSuccessRebootRequired)
                            return DriverOperationResult.RestartRequired;

                        if (silent && proc.ExitCode == ErrorServiceMarkedForDelete)
                            return DriverOperationResult.ServiceMarkedForDelete;


                        if (silent && proc.ExitCode == 0 && !checkReadyAfterExit)
                            return DriverOperationResult.Success;

                        if (silent && proc.ExitCode == 0 && IsPawnIOReadyAfterInstall())
                            return DriverOperationResult.Success;
                    }
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[Installer] попытка {i + 1} не удалась: {ex.Message}");
                }


                await Task.Delay(2000);
                if (checkReadyAfterExit && IsPawnIOReadyAfterInstall())
                {
                    Debug.WriteLine("[Installer] установка подтверждена по реестру.");
                    return DriverOperationResult.Success;
                }


                if (!silent) break;


                if (i < maxRetries - 1)
                {
                    Debug.WriteLine("[Installer] повторная попытка установки...");
                }
            }
            return DriverOperationResult.Failed;
        }

        private void ShowPawnIORestartRequiredMessage(string description)
        {
            ShowMessageBox(description + ("\nПерезагрузите компьютер и снова откройте LiteMonitor."),
                "Требуется перезагрузка",
                MessageBoxIcon.Information);
        }

        private enum DriverOperationResult
        {
            Failed,
            Success,
            AlreadyExists,
            RestartRequired,
            ServiceMarkedForDelete
        }

        private enum DriverInstallMode
        {
            Runtime,
            StartupBeforeHardware
        }

        private enum PawnIOCheckStatus
        {
            NotRequired,
            Missing,
            Outdated,
            Ready
        }

        private sealed class PawnIOCheckResult
        {
            public PawnIOCheckResult(PawnIOCheckStatus status, PawnIOInstallationInfo installation)
            {
                Status = status;
                Installation = installation;
            }

            public PawnIOCheckStatus Status { get; }
            public PawnIOInstallationInfo Installation { get; }
            public bool NeedsInstall => Status == PawnIOCheckStatus.Missing || Status == PawnIOCheckStatus.Outdated;
        }

        private sealed class PawnIOInstallationInfo
        {
            public PawnIOInstallationInfo(bool installed, Version? version, string? versionText, string? quietUninstallString, string? uninstallString)
            {
                Installed = installed;
                Version = version;
                VersionText = versionText;
                QuietUninstallString = quietUninstallString;
                UninstallString = uninstallString;
            }

            public bool Installed { get; }
            public Version? Version { get; }
            public string? VersionText { get; }
            public string? QuietUninstallString { get; }
            public string? UninstallString { get; }
        }

        private void ShowMessageBox(string msg, string title, MessageBoxIcon icon)
        {
            MessageBox.Show(msg, title, MessageBoxButtons.OK, icon);
        }

        /// <summary>

        /// </summary>
        private Task<bool> ShowDownloadDialog(DownloadContext context)
        {
            var tcs = new TaskCompletionSource<bool>();

            void Show()
            {
                try
                {
                    using var dlg = new DownloadDialog(context, _cfg);
                    var result = dlg.ShowDialog();
                    tcs.TrySetResult(result == DialogResult.OK);
                }
                catch (Exception ex)
                {
                    tcs.TrySetException(ex);
                }
            }


            if (Application.OpenForms.Count > 0)
            {
                var form = Application.OpenForms[0];
                if (form != null && !form.IsDisposed && form.IsHandleCreated)
                {
                    if (form.InvokeRequired) form.Invoke(new Action(Show));
                    else Show();
                    return tcs.Task;
                }
            }

            if (Thread.CurrentThread.GetApartmentState() == ApartmentState.STA)
            {
                Show();
            }
            else
            {
                var thread = new Thread(() => Show());
                thread.SetApartmentState(ApartmentState.STA);
                thread.Start();
                thread.Join();
            }

            return tcs.Task;
        }


    }
}
