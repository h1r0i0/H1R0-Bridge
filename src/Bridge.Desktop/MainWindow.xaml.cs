using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using Bridge.Core;
using Bridge.Core.Ipc;
using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace Bridge.Desktop;
public enum BridgeThemeMode { Dark, Light, Schedule, System }
public enum BridgeMotionMode { Full, Reduced, Off }
public enum BridgeVisualIntensity { Soft, Core, Pulse }
public sealed record ThemeSettings(BridgeThemeMode Mode = BridgeThemeMode.Schedule, int Start = 480, int End = 1200, BridgeMotionMode Motion = BridgeMotionMode.Full, BridgeVisualIntensity Intensity = BridgeVisualIntensity.Core)
{
    public bool Valid => Enum.IsDefined(Mode) && Enum.IsDefined(Motion) && Enum.IsDefined(Intensity) && Start is >= 0 and < 1440 && End is >= 0 and < 1440 && Start != End;
    public bool IsDark(int minute, bool systemDark) => Mode switch {
        BridgeThemeMode.Dark => true, BridgeThemeMode.Light => false, BridgeThemeMode.System => systemDark,
        _ => !(Start < End ? minute >= Start && minute < End : minute >= Start || minute < End)
    };
}
public partial class MainWindow : Window
{
    private readonly string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "H1R0", "Bridge", "theme.json");
    private readonly string bindingsPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "H1R0", "Bridge", "bindings.json");
    private DispatcherTimer? recordTimeout;
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(15) };
    private ThemeSettings settings = new();
    private bool? appliedDark;
    private readonly SessionGate gate = new();
    private readonly ReadOnlyTaskQueue taskQueue;
    private bool closing;
    private bool diagnosticBusy;
    private HealthPipeHost? healthHost;
    private long operationGeneration;
    private readonly ChordEngine chords = new();
    private RawChordInput? raw;
    private long inputGeneration;
    private CancellationTokenSource? adbCancellation;
    private string? recording;
    private readonly HashSet<string> recordDown = new(StringComparer.Ordinal);
    private readonly HashSet<string> recordAll = new(StringComparer.Ordinal);
    private readonly Dictionary<string,string[]> defaults = new() {
        ["show"]=["K1D:0","K38:0","K23:0"], ["diagnostics"]=["K1D:0","K38:0","K20:0"], ["stop"]=["K1D:0","K38:0","K01:0"] };
    private readonly Dictionary<string,string[]> current = new();
    public MainWindow()
    {
        taskQueue = new ReadOnlyTaskQueue(gate);
        InitializeComponent();
        SelectPage("home",false);
        SourceInitialized+=(_,_)=>ApplyNativeCaption(appliedDark==true);
        SystemParameters.StaticPropertyChanged+=SystemMotionChanged;
        Closed+=(_,_)=>{SystemParameters.StaticPropertyChanged-=SystemMotionChanged;CancelDecorativeMotion();};
        LoadBindings();
        Deactivated += (_,_)=>{if(recording!=null)CancelRecord();};
        Closed += async (_,_)=>{closing=true;operationGeneration++;StopHealthHost("Канал остановлен");adbCancellation?.Cancel();raw?.Dispose();raw=null;recordTimeout?.Stop();await taskQueue.DisposeAsync();};
        bool themeLoadFailed=false;
        try { if (File.Exists(path)) { var loaded = JsonSerializer.Deserialize<ThemeSettings>(File.ReadAllText(path)); if (loaded is null || !loaded.Valid) throw new InvalidDataException(); settings = loaded; } }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException) { themeLoadFailed=true; }
        StartText.Text = Format(settings.Start); EndText.Text = Format(settings.End);
        if(themeLoadFailed)MessageText.Text="Настройки не прочитаны; использованы стандартные значения.";
        Apply(); timer.Tick += (_, _) => Apply(); timer.Start(); Closed += (_, _) => timer.Stop();
    }
    private void OpenTools(object sender,RoutedEventArgs e)=>SelectPage("tools");
    private void ToggleHomeChannel(object sender,RoutedEventArgs e){if(healthHost!=null)StopHealthHost("Канал остановлен");else StartHealth(sender,e);}
    private void UpdateHomeChannel(){if(HomeChannelButton==null)return;HomeChannelButton.Content=healthHost==null?"Запустить локальный канал":"Остановить локальный канал";HomeChannelButton.IsEnabled=!closing&&GamingCheck?.IsChecked!=true;}
    private void NavigatePage(object sender,RoutedEventArgs e)
    {
        if(sender is RadioButton {Tag:string page})SelectPage(page);
    }
    private void SelectPage(string page,bool animate=true)
    {
        bool changed=page switch {"home"=>HomePage.Visibility!=Visibility.Visible,"tools"=>ToolsPage.Visibility!=Visibility.Visible,"theme"=>ThemePage.Visibility!=Visibility.Visible,_=>HotkeysPage.Visibility!=Visibility.Visible};
        HomePage.Visibility=page=="home"?Visibility.Visible:Visibility.Collapsed;
        ThemePage.Visibility=page=="theme"?Visibility.Visible:Visibility.Collapsed;
        ToolsPage.Visibility=page=="tools"?Visibility.Visible:Visibility.Collapsed;
        HotkeysPage.Visibility=page=="hotkeys"?Visibility.Visible:Visibility.Collapsed;
        NavHome.IsChecked=page=="home";NavTheme.IsChecked=page=="theme";
        NavTools.IsChecked=page=="tools";NavHotkeys.IsChecked=page=="hotkeys";
        ContentScroll.ScrollToHome();
        if(changed&&animate)AnimatePage(page switch {"home"=>HomePage,"tools"=>ToolsPage,"theme"=>ThemePage,_=>HotkeysPage});
    }
    private static string Format(int minute) => $"{minute / 60:00}:{minute % 60:00}";
    private static bool SystemDark() { try { return Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1) is int v && v == 0; } catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException) { return false; } }
    private void Apply()
    {
        var now = DateTime.Now; bool dark = settings.IsDark(now.Hour * 60 + now.Minute, SystemDark());
        if (appliedDark != dark) {
            Resources.MergedDictionaries[0]=new ResourceDictionary { Source=new Uri(dark?"/Bridge.Desktop;component/Tokens.xaml":"/Bridge.Desktop;component/Tokens.Light.xaml",UriKind.Relative) };
            appliedDark = dark;
            ApplyNativeCaption(dark);
        }
        ApplyMotionPreferences();
        ModeDark.IsChecked=settings.Mode==BridgeThemeMode.Dark;
        ModeLight.IsChecked=settings.Mode==BridgeThemeMode.Light;
        ModeSchedule.IsChecked=settings.Mode==BridgeThemeMode.Schedule;
        ModeSystem.IsChecked=settings.Mode==BridgeThemeMode.System;
        StatusText.Text = $"Режим: {settings.Mode switch { BridgeThemeMode.Dark => "Тёмная", BridgeThemeMode.Light => "Светлая", BridgeThemeMode.Schedule => "По времени", _ => "Системная" }}  •  {(dark ? "тёмная" : "светлая")} тема";
    }
    private void Persist(ThemeSettings next)
    {
        try { Directory.CreateDirectory(Path.GetDirectoryName(path)!); string tmp = path + ".tmp"; File.WriteAllText(tmp, JsonSerializer.Serialize(next)); File.Move(tmp, path, true); MessageText.Text = "Настройки сохранены."; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { MessageText.Text = "Изменения применены только до закрытия: не удалось сохранить файл."; }
        settings = next; Apply();
    }
    private void ToggleTheme(object sender, RoutedEventArgs e) => Persist(settings with { Mode = appliedDark == true ? BridgeThemeMode.Light : BridgeThemeMode.Dark });
    private void SetMode(object sender, RoutedEventArgs e) { if (sender is RadioButton { Tag: string value } && Enum.TryParse<BridgeThemeMode>(value, out var mode)) Persist(settings with { Mode = mode }); }
    private void ScheduleChanged(object sender, TextChangedEventArgs e)
    {
        if(StartText==null || EndText==null || SaveScheduleButton==null || MessageText==null)return;
        bool valid=TimeOnly.TryParseExact(StartText.Text,"HH:mm",CultureInfo.InvariantCulture,DateTimeStyles.None,out var a)
            && TimeOnly.TryParseExact(EndText.Text,"HH:mm",CultureInfo.InvariantCulture,DateTimeStyles.None,out var b) && a!=b;
        SaveScheduleButton.IsEnabled=valid;
        foreach(var field in new[]{StartText,EndText})field.SetResourceReference(Control.BorderBrushProperty,valid?"ControlBorder":"ErrorFg");
        MessageText.SetResourceReference(TextBlock.ForegroundProperty,valid?"Muted":"ErrorFg");
        MessageText.Text=valid?"":"Введите разные значения времени в формате ЧЧ:ММ.";
    }
    private void SaveSchedule(object sender, RoutedEventArgs e)
    {
        if (!TimeOnly.TryParseExact(StartText.Text, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var start) || !TimeOnly.TryParseExact(EndText.Text, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var end) || start == end) { MessageText.Text = "Введите разные значения времени в формате ЧЧ:ММ."; return; }
        Persist(settings with {Mode=BridgeThemeMode.Schedule,Start=start.Hour*60+start.Minute,End=end.Hour*60+end.Minute});
    }
    private void GamingChanged(object sender, RoutedEventArgs e) { operationGeneration++; taskQueue.CancelAll(); ClearDiagnosticCard(); SetBusy(false); CancelDecorativeMotion(); gate.SetGaming(GamingCheck.IsChecked == true); if(GamingCheck.IsChecked==true){StopHealthHost("Канал остановлен в игровом режиме");adbCancellation?.Cancel();} if(StartHealthButton!=null)StartHealthButton.IsEnabled=GamingCheck.IsChecked!=true&&healthHost==null; if(GamingCheck.IsChecked==true && HotkeyCheck!=null) HotkeyCheck.IsChecked=false; if(CaptureButton!=null){CaptureButton.IsEnabled=GamingCheck.IsChecked!=true;if(CaptureTipText!=null)CaptureTipText.Text=GamingCheck.IsChecked==true?"Захват заблокирован в игровом режиме.":"Локальный снимок с вашим подтверждением";} if(CaptureScope!=null)CaptureScope.IsEnabled=GamingCheck.IsChecked!=true; UpdateHomeChannel(); ApplyMotionPreferences(); if(ToolStatus != null) ToolStatus.Text = GamingCheck.IsChecked==true?"Захват заблокирован в игровом режиме. Разрешения отозваны.":"Разрешения отозваны при смене игрового режима."; }
    private void StopLocal(object sender, RoutedEventArgs e)
    {
        operationGeneration++; taskQueue.CancelAll(); ClearDiagnosticCard(); SetBusy(false); CancelDecorativeMotion(); StopHealthHost("Канал остановлен"); adbCancellation?.Cancel();
        inputGeneration++;
        if(HotkeyCheck.IsChecked==true) HotkeyCheck.IsChecked=false;
        else { raw?.Dispose(); raw=null; CancelRecord(); }
        ToolStatus.Text = "Локальная сессия остановлена; наблюдение отключено.";
        SelectPage("tools",false);
    }
    private void StartHealth(object sender,RoutedEventArgs e)
    {
        if(closing || healthHost!=null || GamingCheck.IsChecked==true)return;
        var host=HealthPipeHost.StartLocal(TimeSpan.FromMinutes(15));
        healthHost=host;
        HealthEndpoint.Text="";HealthEndpoint.Visibility=Visibility.Collapsed;EndpointActions.Visibility=Visibility.Visible;RevealEndpointButton.Content="Показать адрес";EndpointFeedback.Text="";
        HealthStatus.Text="Локальный канал запущен. Только проверка связи.";
        HomeHealthStatus.Text=HealthStatus.Text; UpdateHomeChannel(); SetHealthVisual(true);
        StartHealthButton.IsEnabled=false;StopHealthButton.IsEnabled=true;
        _=ObserveHealthAsync(host);
    }
    private void RevealEndpoint(object sender,RoutedEventArgs e)
    {
        if(healthHost is not {IsRunning:true} host)return;
        bool reveal=HealthEndpoint.Visibility!=Visibility.Visible;
        HealthEndpoint.Text=reveal?host.PipeName:"";HealthEndpoint.Visibility=reveal?Visibility.Visible:Visibility.Collapsed;
        RevealEndpointButton.Content=reveal?"Скрыть адрес":"Показать адрес";
    }
    private void CopyEndpoint(object sender,RoutedEventArgs e)
    {
        if(healthHost is not {IsRunning:true} host)return;
        try {Clipboard.SetText(host.PipeName);EndpointFeedback.Text="Адрес скопирован.";}
        catch(System.Runtime.InteropServices.ExternalException){EndpointFeedback.Text="Не удалось скопировать. Можно показать адрес.";}
    }
    private void StopHealth(object sender,RoutedEventArgs e)=>StopHealthHost("Канал остановлен");
    private void StopHealthHost(string status)
    {
        var host=healthHost;healthHost=null;
        if(host!=null)_=host.StopAsync(); // observer also awaits and handles the same stop task
        if(HealthStatus==null)return;
        HealthStatus.Text=status;HomeHealthStatus.Text=status;UpdateHomeChannel();SetHealthVisual(false);HealthEndpoint.Text="";HealthEndpoint.Visibility=Visibility.Collapsed;EndpointActions.Visibility=Visibility.Collapsed;EndpointFeedback.Text="";RevealEndpointButton.Content="Показать адрес";
        StartHealthButton.IsEnabled=!closing&&GamingCheck.IsChecked!=true;
        StopHealthButton.IsEnabled=false;
    }
    private async Task ObserveHealthAsync(HealthPipeHost host)
    {
        bool failed=false;
        try {await host.Completion.ConfigureAwait(false);}
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or InvalidOperationException or System.ComponentModel.Win32Exception){failed=true;}
        try {await host.StopAsync().ConfigureAwait(false);}
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or InvalidOperationException or System.ComponentModel.Win32Exception){failed=true;}
        if(Dispatcher.HasShutdownStarted||Dispatcher.HasShutdownFinished)return;
        try {
            await Dispatcher.InvokeAsync(()=>{
                if(!closing&&ReferenceEquals(healthHost,host))
                    StopHealthHost(failed?"Не удалось поддерживать локальный канал.":"Срок действия канала истёк.");
            }).Task.ConfigureAwait(false);
        } catch(OperationCanceledException) when(Dispatcher.HasShutdownStarted||Dispatcher.HasShutdownFinished){}
    }
    private void ClearDiagnosticCard()
    {
        if(DiagnosticCard==null)return;
        DiagnosticCard.Visibility=Visibility.Collapsed;DiagnosticOs.Text="";DiagnosticArch.Text="";DiagnosticCpu.Text="";
    }
    private async void LocalDiagnostics(object sender, RoutedEventArgs e)
    {
        if(closing || diagnosticBusy || adbCancellation!=null)return;
        long generation=++operationGeneration;
        long lease=gate.GrantLocalLease(Permission.Diagnostics, TimeSpan.FromSeconds(15));
        diagnosticBusy=true;
        SetBusy(true);
        ClearDiagnosticCard();
        ToolStatus.Text="Получение локальной диагностики...";
        try {
            var result=await taskQueue.EnqueueDiagnostics(lease).ConfigureAwait(false);
            if(Dispatcher.HasShutdownStarted || Dispatcher.HasShutdownFinished)return;
            await Dispatcher.InvokeAsync(() => {
                try {
                    if(closing || generation!=operationGeneration || !gate.AllowsLease(Permission.Diagnostics,lease))return;
                    if(result is {Status:LocalTaskStatus.Completed,Summary:{ } data}){
                        DiagnosticOs.Text=data.Os;DiagnosticArch.Text=data.Architecture.ToString();DiagnosticCpu.Text=data.LogicalProcessors.ToString(CultureInfo.InvariantCulture);
                        DiagnosticCard.Visibility=Visibility.Visible;ToolStatus.Text="Диагностика завершена.";
                    }else ToolStatus.Text="Диагностика не выполнена: "+result.Status;
                } finally { diagnosticBusy=false; SetBusy(false); }
            }).Task.ConfigureAwait(false);
        } catch(OperationCanceledException) when(Dispatcher.HasShutdownStarted || Dispatcher.HasShutdownFinished) {
            // The window dispatcher is no longer able to accept UI work.
        } finally { gate.StopLease(lease); }

    }
    private void InspectFile(object sender, RoutedEventArgs e)
    {
        if(closing||diagnosticBusy||adbCancellation!=null)return;
        if(GamingCheck.IsChecked==true) return;
        var picker=new OpenFileDialog { CheckFileExists=true, Multiselect=false, Title="Выберите файл для просмотра свойств" };
        if(picker.ShowDialog(this)!=true || closing || GamingCheck.IsChecked==true || diagnosticBusy || adbCancellation!=null) return;
        ClearDiagnosticCard();
        long lease=gate.GrantLocalLease(Permission.Files,TimeSpan.FromSeconds(15));
        try { if(gate.AllowsLease(Permission.Files,lease)) { var info=new FileInfo(picker.FileName); ToolStatus.Text=$"{info.Name}\nРазмер: {info.Length:N0} байт\nИзменён: {info.LastWriteTime:g}"; } }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) { ToolStatus.Text="Не удалось прочитать свойства файла."; }
        finally { gate.StopLease(lease); }
    }
    private void CaptureScreen(object sender, RoutedEventArgs e)
    {
        if(closing||diagnosticBusy||adbCancellation!=null)return;
        if(GamingCheck.IsChecked==true) { ToolStatus.Text="Захват заблокирован в игровом режиме."; return; }
        bool all = CaptureScope.SelectedIndex==1;
        string scope=all?"всех мониторов":"основного монитора";
        if(MessageBox.Show(this,$"Сделать локальный снимок {scope}? Снимок может содержать личные данные.","H1R0 Bridge",MessageBoxButton.YesNo,MessageBoxImage.Question)!=MessageBoxResult.Yes) return;
        if(closing||diagnosticBusy||GamingCheck.IsChecked==true||adbCancellation!=null)return;
        ClearDiagnosticCard();
        long lease=gate.GrantLocalLease(Permission.Screen,TimeSpan.FromSeconds(15));
        try {
            if(!gate.AllowsLease(Permission.Screen,lease)) return;
            var image=LocalCapture.Capture(all);
            var picker=new SaveFileDialog { Filter="PNG|*.png",DefaultExt=".png",AddExtension=true,FileName=$"bridge-{DateTime.Now:yyyyMMdd-HHmmss}.png",OverwritePrompt=false };
            if(picker.ShowDialog(this)==true && gate.AllowsLease(Permission.Screen,lease)) { LocalCapture.SavePng(image,picker.FileName); ToolStatus.Text=$"Снимок {scope} сохранён локально."; }
            else ToolStatus.Text="Сохранение отменено или истекло разрешение.";
        } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException) { ToolStatus.Text="Не удалось сохранить снимок. Проверьте разрешение и выберите новый файл."; }
        finally { gate.StopLease(lease); }
    }
    private async void ListAdb(object sender,RoutedEventArgs e)
    {
        if(closing||diagnosticBusy||GamingCheck.IsChecked==true||adbCancellation!=null)return;
        var picker=new OpenFileDialog{Filter="Android Debug Bridge (adb.exe)|adb.exe",CheckFileExists=true,Multiselect=false,Title="Выберите проверенный adb.exe из Android Platform Tools"};
        if(picker.ShowDialog(this)!=true)return;
        if(MessageBox.Show(this,"Запустить выбранный adb.exe с командой devices -l? Может запуститься локальный ADB-сервер. Используйте только доверенный файл из Platform Tools.","H1R0 Bridge",MessageBoxButton.YesNo,MessageBoxImage.Question)!=MessageBoxResult.Yes)return;
        if(closing||diagnosticBusy||GamingCheck.IsChecked==true||adbCancellation!=null)return;
        long generation=++operationGeneration;
        using var cancel=new CancellationTokenSource();adbCancellation=cancel;AdbButton.IsEnabled=false;SetBusy(true);
        ClearDiagnosticCard();
        long lease=gate.GrantLocalLease(Permission.Adb,TimeSpan.FromSeconds(15));
        try{ToolStatus.Text="Чтение списка ADB...";var result=await AdbDiagnostics.ListDevices(picker.FileName,cancel.Token);if(!closing&&generation==operationGeneration&&gate.AllowsLease(Permission.Adb,lease)&&!cancel.IsCancellationRequested)ToolStatus.Text=result;}
        catch(OperationCanceledException){if(!closing&&generation==operationGeneration)ToolStatus.Text="ADB: отменено или истёк таймаут.";}
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception){if(!closing&&generation==operationGeneration)ToolStatus.Text="Не удалось получить список ADB. Проверьте Platform Tools.";}
        finally{gate.StopLease(lease);adbCancellation=null;if(!closing){AdbButton.IsEnabled=true;SetBusy(false);}}
    }
    private void HotkeysChanged(object sender,RoutedEventArgs e)
    {
        if(HotkeyStatus==null)return;
        if(HotkeyCheck.IsChecked!=true){inputGeneration++;raw?.Dispose();raw=null;CancelRecord();HotkeyStatus.Text="Наблюдение выключено.";return;}
        if(GamingCheck.IsChecked==true){HotkeyCheck.IsChecked=false;return;}
        try {raw ??= new RawChordInput((HwndSource)PresentationSource.FromVisual(this)!,OnRaw,ResetRaw,ObserveKey);ShowBindings();}
        catch(Exception ex) when(ex is System.ComponentModel.Win32Exception or InvalidOperationException or ArgumentNullException){HotkeyCheck.IsChecked=false;HotkeyStatus.Text="Не удалось включить наблюдение.";}
    }
    private bool ObserveKey(string key)=>recording!=null?IsActive:current.Values.Any(keys=>keys.Contains(key,StringComparer.Ordinal));
    private void LoadBindings()
    {
        var selected=defaults;
        try{
            if(File.Exists(bindingsPath)){
                var loaded=JsonSerializer.Deserialize<Dictionary<string,string[]>>(File.ReadAllText(bindingsPath));
                if(loaded==null||!defaults.Keys.ToHashSet().SetEquals(loaded.Keys))throw new InvalidDataException();
                var candidate=new ChordEngine();
                foreach(var entry in loaded){if(entry.Value==null||entry.Value.Any(k=>k==null||!System.Text.RegularExpressions.Regex.IsMatch(k,@"^(K[0-9A-F]{2}:[0246]|Mouse [1-5]|Wheel (Up|Down|Left|Right))$")))throw new InvalidDataException();candidate.Set(entry.Key,entry.Value);}
                selected=loaded;
            }
        }catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException or InvalidOperationException or InvalidDataException){HotkeyStatus.Text="Некорректный файл сочетаний; применены стандартные.";}
        foreach(var entry in selected){chords.Set(entry.Key,entry.Value);current[entry.Key]=entry.Value;} RenderBindingRows();
    }
    private bool SaveBindings()
    {
        try{Directory.CreateDirectory(Path.GetDirectoryName(bindingsPath)!);var temp=bindingsPath+"."+Guid.NewGuid().ToString("N")+".tmp";try{File.WriteAllText(temp,JsonSerializer.Serialize(current));File.Move(temp,bindingsPath,true);}finally{if(File.Exists(temp))File.Delete(temp);}return true;}
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){return false;}
    }
    private void ResetBindings(object sender,RoutedEventArgs e)
    {
        raw?.Clear();CancelRecord();foreach(var action in current.Keys.ToArray())chords.Remove(action);current.Clear();foreach(var entry in defaults){chords.Set(entry.Key,entry.Value);current[entry.Key]=entry.Value;}ShowBindings();if(!SaveBindings())HotkeyStatus.Text+="\nНе удалось сохранить; действует до закрытия.";
    }
    private static string KeyLabel(string key)
    {
        string? known=key switch {
            "K1D:0"=>"Лев. Ctrl","K1D:2"=>"Прав. Ctrl","K38:0"=>"Лев. Alt","K38:2"=>"Прав. Alt",
            "K2A:0"=>"Лев. Shift","K36:0"=>"Прав. Shift","K5B:2"=>"Лев. Win","K5C:2"=>"Прав. Win",
            "K01:0"=>"Esc","K1C:0"=>"Enter","K1C:2"=>"Num Enter","K39:0"=>"Пробел","K0F:0"=>"Tab",
            "K0E:0"=>"Backspace","K53:2"=>"Delete","K52:2"=>"Insert","K47:2"=>"Home","K4F:2"=>"End",
            "K48:2"=>"↑","K50:2"=>"↓","K4B:2"=>"←","K4D:2"=>"→","K49:2"=>"PgUp","K51:2"=>"PgDn",
            "Mouse 1"=>"ЛКМ","Mouse 2"=>"ПКМ","Mouse 3"=>"СКМ","Mouse 4"=>"Мышь 4","Mouse 5"=>"Мышь 5",
            "Wheel Up"=>"Колесо ↑","Wheel Down"=>"Колесо ↓","Wheel Left"=>"Колесо ←","Wheel Right"=>"Колесо →",_=>null};
        if(known!=null)return known;
        if(key.Length==5&&key[0]=='K'&&key[3]==':'&&key[4]=='0'&&int.TryParse(key.AsSpan(1,2),NumberStyles.HexNumber,CultureInfo.InvariantCulture,out int scan)){
            if(scan is >=0x02 and <=0x0B)return "1234567890"[scan-0x02].ToString();
            if(scan is >=0x10 and <=0x19)return "QWERTYUIOP"[scan-0x10].ToString();
            if(scan is >=0x1E and <=0x26)return "ASDFGHJKL"[scan-0x1E].ToString();
            if(scan is >=0x2C and <=0x32)return "ZXCVBNM"[scan-0x2C].ToString();
            if(scan is >=0x3B and <=0x44)return $"F{scan-0x3A}";
            if(scan==0x57)return "F11";if(scan==0x58)return "F12";
        }
        return "Другая клавиша";
    }
    private void RenderBindingRows()
    {
        BindingRows.Children.Clear();
        foreach(var action in new[]{"show","diagnostics","stop"}){
            if(!current.TryGetValue(action,out var keys))continue;
            var row=new StackPanel{Margin=new Thickness(0)};
            var label=new TextBlock{Text=action switch {"show"=>"Вызов окна","diagnostics"=>"Диагностика",_=>"Аварийная остановка"},FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,0,5)};
            row.Children.Add(label);
            var caps=new WrapPanel();
            bool first=true;
            foreach(var key in keys){
                var group=new StackPanel{Orientation=Orientation.Horizontal};
                if(!first){var plus=new TextBlock{Text="+",FontSize=12,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,5,5)};plus.SetResourceReference(TextBlock.ForegroundProperty,"Muted");group.Children.Add(plus);}first=false;
                var cap=new Border{BorderThickness=new Thickness(1),Padding=new Thickness(7,4,7,4),Margin=new Thickness(0,0,5,5)};
                cap.SetResourceReference(Border.CornerRadiusProperty,"RadiusKeycap");cap.SetResourceReference(Border.BackgroundProperty,"Bg");cap.SetResourceReference(Border.BorderBrushProperty,"ControlBorder");
                var value=new TextBlock{Text=KeyLabel(key),FontSize=12,FontWeight=FontWeights.Medium,TextWrapping=TextWrapping.NoWrap};
                value.SetResourceReference(TextBlock.ForegroundProperty,"Fg");
                System.Windows.Documents.Typography.SetNumeralAlignment(value,FontNumeralAlignment.Tabular);
                cap.Child=value;group.Children.Add(cap);caps.Children.Add(group);
            }
            row.Children.Add(caps);var card=new Border{Child=row,BorderThickness=new Thickness(1),Padding=new Thickness(10),Margin=new Thickness(0,0,0,12)};card.SetResourceReference(Border.CornerRadiusProperty,"RadiusSmall");card.SetResourceReference(Border.BorderBrushProperty,"Outline");card.SetResourceReference(Border.BackgroundProperty,"Soft");BindingRows.Children.Add(card);
        }
    }
    private void ShowBindings(){RenderBindingRows();HotkeyStatus.Text=raw!=null?"Наблюдение включено.":"Наблюдение выключено.";}

    private void ResetRaw(){recordTimeout?.Stop();chords.Reset();recording=null;recordDown.Clear();recordAll.Clear();}
    private void CancelRecord(){ResetRaw();if(raw!=null)ShowBindings();}
    private void CancelBinding(object sender,RoutedEventArgs e)=>CancelRecord();
    private void RecordBinding(object sender,RoutedEventArgs e)
    {
        if(raw==null||GamingCheck.IsChecked==true){HotkeyStatus.Text="Сначала включите наблюдение.";return;}
        if(sender is not Button {Tag:string action})return;
        raw.Clear();recording=action;recordTimeout ??= new DispatcherTimer{Interval=TimeSpan.FromSeconds(15)};
        recordTimeout.Stop();recordTimeout.Tick-=RecordExpired;recordTimeout.Tick+=RecordExpired;recordTimeout.Start();HotkeyStatus.Text="Нажмите сочетание клавиш или кнопок мыши, затем отпустите все. Не переключайте окно.";
    }
    private void RecordExpired(object? sender,EventArgs e){CancelRecord();HotkeyStatus.Text="Запись отменена по таймауту.";}
    private void OnRaw(string key,bool pressed)
    {
        if(GamingCheck.IsChecked==true)return;
        if(recording!=null){
            if(!IsActive){CancelRecord();return;}
            if(pressed){recordDown.Add(key);recordAll.Add(key);if(recordAll.Count>12){CancelRecord();HotkeyStatus.Text="Не более 12 кнопок.";}return;}
            recordDown.Remove(key);if(recordDown.Count!=0||recordAll.Count==0)return;
            var action=recording;var keys=recordAll.Order().ToArray();ResetRaw();
            try{chords.Set(action,keys);current[action]=keys;ShowBindings();if(!SaveBindings())HotkeyStatus.Text+="\nНе удалось сохранить; действует до закрытия.";}catch(Exception ex) when(ex is ArgumentException or InvalidOperationException){HotkeyStatus.Text="Сочетание конфликтует или слишком длинное. Старое сохранено.";}return;
        }
        long generation=inputGeneration;
        foreach(var action in chords.Change(key,pressed)) Dispatcher.BeginInvoke(new Action(()=>{
            if(generation!=inputGeneration||raw==null||GamingCheck.IsChecked==true||recording!=null)return;
            if(action=="stop")StopLocal(this,new RoutedEventArgs());
            else if(action=="diagnostics")LocalDiagnostics(this,new RoutedEventArgs());
            else if(action=="show"){if(WindowState==WindowState.Minimized)WindowState=WindowState.Normal;Activate();}
        }));
    }

}
