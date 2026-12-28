using System.Collections;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Net.Security;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using PCMonitoring;
using PCMonitoring.src.Core;
using PCMonitoring.src.Plugins;
using PCMonitoring.src.Plugins.Native;
using PCMonitoring.src.SystemServices;
using PCMonitoring.src.WebServer;
using LibreHardwareMonitor.Hardware;

internal static class Program
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private static int _passed;
    private static int _failed;

    private static async Task<int> Main()
    {
        
        typeof(Settings).GetField("_instance", BindingFlags.Static | BindingFlags.NonPublic)!.SetValue(null, new Settings());
        SettingsHelper.GlobalBlockSave = true;
        await Run("Авторежим сохраняет вентилятор основной видеокарты", () => GpuTest("", checkFan: true));
        await Run("Недействительный выбор GPU обновляется в авторежиме", () => GpuTest("Несуществующая видеокарта"));
        await Run("Старый выбор одноимённой GPU обновляется в авторежиме", () => GpuTest("Одноимённая видеокарта", duplicate: true));
        await Run("Действительный выбор GPU сохраняет строгий сбор одной карты", () => GpuTest("/gpu/primary", explicitSelection: true));
        await Run("При отключённом мониторинге GPU прогрев не выполняется", GpuDisabledTest);
        await Run("Датчики, появившиеся после первого обновления, добавляются в карту", GpuDelayedTest);
        foreach (var (name, nominal, percent, registry, expected) in new (string, float?, float?, float, float?)[]
        {
            ("Номинальная частота с процентом турбо", 3000, 150, 2500, 4500),
            ("Номинальная частота с процентом снижения", 3000, 50, 2500, 1500),
            ("Без счётчика номинала используется база из реестра", null, 160, 2500, 4000),
            ("Без процента используется номинальное значение", 3000, null, 2500, 3000),
            ("Без счётчиков используется аппаратный датчик", null, null, 2500, null),
            ("Отклонение нечислового процента производительности", 3000, float.NaN, 2500, null),
            ("Отклонение бесконечного процента производительности", 3000, float.PositiveInfinity, 2500, null),
            ("Отклонение отрицательного процента", 3000, -1, 2500, null),
            ("Отклонение нулевого процента", 3000, 0, 2500, null),
            ("Отклонение завышенной частоты после пересчёта", 3000, 1000, 2500, null),
            ("Отклонение недействительной базовой частоты", null, 100, float.NaN, null)
        })
        {
            await Run("Частота CPU: " + name, () =>
            {
                var method = typeof(PerformanceCounterManager).GetMethod("ResolveCpuFrequency", BindingFlags.Static | BindingFlags.NonPublic)!;
                float? actual = (float?)method.Invoke(null, new object?[] { nominal, percent, registry });
                Check(actual == expected, "Резервный расчёт частоты не совпал с ожидаемым");
                return Task.CompletedTask;
            });
        }
        await Run("Пароль со спецсимволами проходит аутентификацию, дубли параметров отклоняются", AuthTest);
        await Run("Неполные заголовки не попадают в обработку снимка", PartialHeaderTest);
        await Run("Медленный запрос освобождает соединение по тайм-ауту", HeaderTimeoutTest);
        await Run("Слишком большой заголовок не попадает в обработку снимка", HeaderSizeTest);
        await Run("Плагин акций использует глобальный API", StockTest);
        await Run("Значения ОЗУ и видеопамяти согласованы с настраиваемыми единицами", MemoryTest);
        await Run("TLS: плагин отклоняет недоверенный сертификат", async () =>
        {
            using var executor = new PluginExecutor();
            var http = (HttpClient)typeof(PluginExecutor).GetField("_http", Private)!.GetValue(executor)!;
            await RejectUntrustedCertificate(_ => http);
        });
        await Run("TLS: прокси плагина отклоняет недоверенный сертификат", async () =>
        {
            using var executor = new PluginExecutor();
            var getClient = typeof(PluginExecutor).GetMethod("GetClient", Private)!;
            await RejectUntrustedCertificate(port => (HttpClient)getClient.Invoke(executor, new object[] { "http://127.0.0.1:" + port })!, proxy: true);
        });
        foreach (var type in new[] { typeof(NetworkSpeedTester) })
        {
            await Run("TLS：" + type.Name + " отклоняет недоверенный сертификат", async () =>
            {
                var http = (HttpClient)type.GetField("http", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!;
                await RejectUntrustedCertificate(_ => http);
            });
        }
        await Run("TLS: нативный клиент котировок отклоняет недоверенный сертификат", async () =>
        {
            using var http = (HttpClient)typeof(CryptoNative).GetMethod("CreateClient", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, null)!;
            await RejectUntrustedCertificate(_ => http);
        });

        Console.WriteLine($"Проверка выпуска: пройдено {_passed}, провалено {_failed}.");
        return _failed == 0 ? 0 : 1;
    }

    private static Task GpuTest(string preference, bool checkFan = false, bool explicitSelection = false, bool duplicate = false)
    {
        var primary = Hardware(HardwareType.GpuNvidia, duplicate ? "Одноимённая видеокарта" : "Основная видеокарта", "primary");
        var secondary = Hardware(HardwareType.GpuIntel, duplicate ? "Одноимённая видеокарта" : "Intel UHD", "secondary");
        Proxy(primary).Values["Sensors"] = new[] { Sensor(primary, "GPU Core", SensorType.Load), Sensor(primary, "Fan", SensorType.Fan) };
        Proxy(secondary).Values["Sensors"] = new[] { Sensor(secondary, "GPU Core", SensorType.Temperature), Sensor(secondary, "Fan", SensorType.Fan) };
        var computer = Computer(primary, secondary);
        var cfg = new Settings { PreferredGpu = preference };
        cfg.MonitorItems.Clear();
        cfg.MonitorItems.Add(new MonitorItemConfig { Key = "GPU.Load", VisibleInPanel = true });
        var map = new SensorMap();
        map.Rebuild(computer, cfg);
        if (checkFan)
        {
            Check(map.TryGetSensor("GPU.Fan", out var fan) && ReferenceEquals(fan!.Hardware, primary), "Вентилятор карты с низким приоритетом перекрыл вентилятор основной");
        }
        else
        {
            var monitor = (HardwareMonitor)RuntimeHelpers.GetUninitializedObject(typeof(HardwareMonitor));
            typeof(HardwareMonitor).GetField("_cfg", Private)!.SetValue(monitor, cfg);
            typeof(HardwareMonitor).GetField("_sensorMap", Private)!.SetValue(monitor, map);
            bool refresh = (bool)typeof(HardwareMonitor).GetMethod("ShouldUpdateGpuHardware", Private)!.Invoke(monitor, new object[] { secondary })!;
            Check(refresh == !explicitSelection, "Правило обновления GPU не совпадает с правилом выбора карты");
            Check(map.TryGetSensor("GPU.Temp", out _) == !explicitSelection, "Диапазон сопоставления GPU не соответствует ожидаемому");
        }
        return Task.CompletedTask;
    }

    private static Task GpuDisabledTest()
    {
        var gpu = Hardware(HardwareType.GpuNvidia, "Основная видеокарта", "primary");
        var cfg = new Settings();
        cfg.MonitorItems.Clear();
        new SensorMap().Rebuild(Computer(gpu), cfg);
        Check(Proxy(gpu).Updates == 0, "GPU прогревается даже при отключённом мониторинге");
        return Task.CompletedTask;
    }

    private static Task GpuDelayedTest()
    {
        var gpu = Hardware(HardwareType.GpuNvidia, "Основная видеокарта", "primary");
        Proxy(gpu).OnUpdate = () => Proxy(gpu).Values["Sensors"] = new[] { Sensor(gpu, "GPU Core", SensorType.Load) };
        var cfg = new Settings();
        cfg.MonitorItems.Clear();
        cfg.MonitorItems.Add(new MonitorItemConfig { Key = "GPU.Load", VisibleInPanel = true });
        var map = new SensorMap();
        map.Rebuild(Computer(gpu), cfg);
        Check(Proxy(gpu).Updates == 1 && map.TryGetSensor("GPU.Load", out _), "Датчики первого обновления не сопоставлены");
        return Task.CompletedTask;
    }

    private static Task AuthTest()
    {
        var manager = new WebSessionManager(_ => { });
        var auth = typeof(WebSessionManager).GetMethod("CheckAuth", Private)!;
        bool Accept(string target) => (bool)auth.Invoke(manager, new object[] { $"GET {target} HTTP/1.1\r\nHost: localhost\r\n\r\n" })!;
        try
        {
            foreach (var password in new[] { "тест пароль+&=?", "a+b", "a b", "plain" })
            {
                Settings.Load().WebServerPassword = password;
                string encoded = Uri.EscapeDataString(password);
                Check(Accept("/api/snapshot?pwd=" + encoded), "Аутентификация закодированного пароля не прошла");
                Check(!Accept("/api/snapshot?pwd=wrong"), "Неверный пароль прошёл аутентификацию");
                Check(!Accept("/api/snapshot?pwd=" + encoded + "&pwd=wrong"), "Повторяющийся параметр пароля должен отклоняться");
                Check(!Accept("/api/snapshot?other=pwd=" + encoded), "Неотдельный параметр прошёл аутентификацию");
            }
        }
        finally { Settings.Load().WebServerPassword = ""; }
        return Task.CompletedTask;
    }

    private static async Task PartialHeaderTest()
    {
        await WithConnection(async (client, stream, handler) =>
        {
            await stream.WriteAsync(Encoding.ASCII.GetBytes("GET /api/snapshot HTTP/1.1\r\nHost: localhost\r\n"));
            client.Client.Shutdown(SocketShutdown.Send);
            byte[] buffer = new byte[1024];
            int count = await stream.ReadAsync(buffer).AsTask().WaitAsync(TimeSpan.FromSeconds(2));
            Check(count == 0, "При неполном заголовке снимок не должен возвращаться");
            await handler.WaitAsync(TimeSpan.FromSeconds(2));
        });
    }

    private static async Task HeaderTimeoutTest()
    {
        await WithConnection(async (_, stream, handler) =>
        {
            await stream.WriteAsync(Encoding.ASCII.GetBytes("GET / HTTP/1.1\r\n"));
            await handler.WaitAsync(TimeSpan.FromSeconds(7));
            byte[] buffer = new byte[1];
            Check(await stream.ReadAsync(buffer).AsTask().WaitAsync(TimeSpan.FromSeconds(1)) == 0, "Соединение не освобождено после тайм-аута");
        });
    }

    private static async Task HeaderSizeTest()
    {
        await WithConnection(async (_, stream, handler) =>
        {
            await stream.WriteAsync(Encoding.ASCII.GetBytes("GET /api/snapshot HTTP/1.1\r\nPadding: " + new string('a', 8192)));
            await handler.WaitAsync(TimeSpan.FromSeconds(2));
            byte[] buffer = new byte[1];
            try { Check(await stream.ReadAsync(buffer).AsTask().WaitAsync(TimeSpan.FromSeconds(1)) == 0, "При слишком большом запросе снимок не должен возвращаться"); }
            catch (IOException) { }
        });
    }

    private static async Task WithConnection(Func<TcpClient, NetworkStream, Task, Task> test)
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        using var client = new TcpClient();
        await client.ConnectAsync((IPEndPoint)listener.LocalEndpoint);
        using var accepted = await listener.AcceptTcpClientAsync();
        var manager = new WebSessionManager(w => { w.WriteStartObject(); w.WriteEndObject(); });
        var handler = manager.HandleClientAsync(accepted);
        try { await test(client, client.GetStream(), handler); }
        finally
        {
            client.Close();
            listener.Stop();
            manager.Stop();
            await handler.WaitAsync(TimeSpan.FromSeconds(2));
        }
    }

    private static Task StockTest()
    {
        var template = JsonSerializer.Deserialize<PluginTemplate>(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Stock.json")))!;
        string url = template.Execution.Steps![0].Url ?? "";
        Check(url.Contains("finance.yahoo.com", StringComparison.OrdinalIgnoreCase), "Плагин акций должен использовать Yahoo Finance");
        return Task.CompletedTask;
    }

    private static async Task RejectUntrustedCertificate(Func<int, HttpClient> getClient, bool proxy = false)
    {
        
        using var key = RSA.Create(2048);
        var request = new CertificateRequest("CN=localhost", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        var names = new SubjectAlternativeNameBuilder();
        names.AddIpAddress(IPAddress.Loopback);
        names.AddDnsName("localhost");
        request.CertificateExtensions.Add(names.Build());
        using var generated = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
        
        using var certificate = new X509Certificate2(generated.Export(X509ContentType.Pfx));
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var serve = Task.Run(async () =>
        {
            using var socket = await listener.AcceptTcpClientAsync(timeout.Token);
            var network = socket.GetStream();
            if (proxy)
            {
                var header = new StringBuilder();
                var one = new byte[1];
                while (!header.ToString().EndsWith("\r\n\r\n"))
                {
                    int count = await network.ReadAsync(one, timeout.Token);
                    if (count == 0 || header.Length > 8192) throw new IOException("Неполный запрос прокси");
                    header.Append((char)one[0]);
                }
                Check(header.ToString().StartsWith("CONNECT "), "Должен создаваться туннель через явный прокси");
                await network.WriteAsync(Encoding.ASCII.GetBytes("HTTP/1.1 200 Connection Established\r\n\r\n"), timeout.Token);
            }
            using var ssl = new SslStream(network);
            try
            {
                await ssl.AuthenticateAsServerAsync(new SslServerAuthenticationOptions { ServerCertificate = certificate }, timeout.Token);
                var buffer = new byte[4096];
                int count = await ssl.ReadAsync(buffer, timeout.Token);
                if (count > 0)
                    await ssl.WriteAsync(Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Length: 2\r\nConnection: close\r\n\r\n{}"), timeout.Token);
            }
            catch (AuthenticationException) { }
            catch (IOException) { }
        });
        try
        {
            var http = getClient(port);
            bool rejected = false;
            try { await http.GetStringAsync(proxy ? "https://localhost/" : $"https://127.0.0.1:{port}/", timeout.Token); }
            catch (HttpRequestException ex) when (ex.InnerException is AuthenticationException) { rejected = true; }
            Check(rejected, "Недоверенный сертификат принят или запрос не дошёл до проверки");
        }
        finally
        {
            timeout.Cancel();
            listener.Stop();
            try { await serve; } catch (OperationCanceledException) { }
        }
    }

    private static Task MemoryTest()
    {
        var cfg = Settings.Load();
        cfg.MemoryDisplayMode = 1;
        Settings.DetectedRamTotalGB = 32;
        Settings.DetectedGpuVramTotalGB = 8;
        foreach (string key in new[] { "MEM.Load", "GPU.VRAM" })
        {
            string expectedCapacity = key == "MEM.Load" ? "16.0" : "4.00";
            Check(MetricUtils.GetValueStr(key, 50, false, "%") == "50.0", "Единица % не сохранила процентное значение");
            Check(MetricUtils.GetValueStr(key, 50, false, "{u}") == expectedCapacity, "Ошибка преобразования объёма по умолчанию");
            var item = new MetricItem { Key = key, DisplayValue = 50, BoundConfig = new MonitorItemConfig { Key = key, UnitPanel = "%", UnitTaskbar = "{u}" } };
            Check(item.GetFormattedText(false) == "50.0%", "Форматирование панели не совпадает");
            Check(item.GetFormattedText(true) == expectedCapacity + "GB", "Форматирование панели задач не совпадает");
        }
        return Task.CompletedTask;
    }

    private static IHardware Hardware(HardwareType type, string name, string id)
    {
        var hardware = DispatchProxy.Create<IHardware, StubProxy>();
        Proxy(hardware).Values = new() { ["HardwareType"] = type, ["Name"] = name, ["Identifier"] = new Identifier("gpu", id), ["Sensors"] = Array.Empty<ISensor>(), ["SubHardware"] = Array.Empty<IHardware>() };
        return hardware;
    }

    private static ISensor Sensor(IHardware hardware, string name, SensorType type)
    {
        var sensor = DispatchProxy.Create<ISensor, StubProxy>();
        Proxy(sensor).Values = new() { ["Hardware"] = hardware, ["Name"] = name, ["SensorType"] = type, ["Value"] = 50f };
        return sensor;
    }

    private static Computer Computer(params IHardware[] hardware)
    {
        var computer = new Computer();
        var field = typeof(Computer).GetField("_groups", Private)!;
        var groupType = field.FieldType.GenericTypeArguments[0];
        object group = DispatchProxy.Create(groupType, typeof(StubProxy));
        Proxy(group).Values["Hardware"] = hardware;
        ((IList)field.GetValue(computer)!).Add(group);
        return computer;
    }

    private static StubProxy Proxy(object value) => (StubProxy)value;
    private static void Check(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    private static async Task Run(string name, Func<Task> test)
    {
        try { await test(); _passed++; Console.WriteLine("Пройдено: " + name); }
        catch (Exception ex) { _failed++; Console.WriteLine($"Провалено: {name}: {ex.GetBaseException().Message}"); }
    }
}


public class StubProxy : DispatchProxy
{
    public Dictionary<string, object?> Values = new();
    public Action? OnUpdate;
    public int Updates;
    protected override object? Invoke(MethodInfo? method, object?[]? args)
    {
        if (method!.Name == "Update") { Updates++; OnUpdate?.Invoke(); return null; }
        if (method.Name.StartsWith("get_")) return Values.GetValueOrDefault(method.Name[4..]);
        return null;
    }
}
