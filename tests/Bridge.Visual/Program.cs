using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Bridge.Desktop;

internal static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        if(args.Length!=1) return 2;
        var output=Path.GetFullPath(args[0]);Directory.CreateDirectory(output);
        var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
        var checks=new List<string>();
        MainWindow? w=null;
        try {
            w=new MainWindow { Width=900, Height=700, Left=0, Top=0 };
            w.Show(); Pump(w);
            var root=(Grid)w.Content;
            var scroll=(ScrollViewer)w.FindName("ContentScroll");
            void Check(bool ok,string name){if(!ok)throw new Exception(name);checks.Add(name);Console.WriteLine("PASS "+name);}
            T Named<T>(string name) where T:FrameworkElement => (T)(w.FindName(name)??throw new Exception(name));
            string Status(string name)=>Named<TextBlock>(name).Text;
            IEnumerable<T> Desc<T>(DependencyObject root) where T:DependencyObject {
                if(root is T typed)yield return typed;
                for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++)
                    foreach(var child in Desc<T>(VisualTreeHelper.GetChild(root,i)))yield return child;
            }
            Button Btn(string caption)=>Desc<Button>(root).Single(b=>Equals(b.Content,caption));
            void Click(Button b){b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent,b));Pump(w);}
            void Mode(string name){
                var radio=Named<RadioButton>(name);
                radio.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent,radio));Pump(w);
                var selected=new[]{"ModeDark","ModeLight","ModeSchedule","ModeSystem"}.Where(n=>Named<RadioButton>(n).IsChecked==true).ToArray();
                Check(selected.SequenceEqual(new[]{name}),"exactly one active theme mode "+name);
                radio.ApplyTemplate();Pump(w);
                Check(radio.Template.FindName("SelectedMark",radio) is TextBlock {Visibility:Visibility.Visible},"active theme has non-colour marker "+name);
            }
            void Go(string page){
                var nav=Named<RadioButton>(page);
                nav.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent,nav));Pump(w);
                Check(nav.IsChecked==true,"navigation selected "+page);
                nav.ApplyTemplate();Pump(w);
                Check(nav.Template.FindName("NavIcon",nav) is System.Windows.Shapes.Path {Data:not null},"navigation vector icon "+page);
            }
            void RenderVisual(FrameworkElement element,string name,double scale=1){
                Pump(w);
                var width=(int)Math.Ceiling(element.ActualWidth*scale);var height=(int)Math.Ceiling(element.ActualHeight*scale);
                if(width<1||height<1)throw new Exception("WPF layout missing");
                var bmp=new RenderTargetBitmap(width,height,96*scale,96*scale,PixelFormats.Pbgra32);
                // Render the live visual's own bounds, not its parent-relative layout
                // offset. The prior direct render could crop the right/bottom margin.
                var visual=new DrawingVisual();
                using(var dc=visual.RenderOpen()){
                    dc.DrawRectangle((Brush)w.Resources["Bg"],null,new Rect(0,0,element.ActualWidth,element.ActualHeight));
                    dc.DrawRectangle(new VisualBrush(element){Stretch=Stretch.Fill,AlignmentX=AlignmentX.Left,AlignmentY=AlignmentY.Top,ViewboxUnits=BrushMappingMode.Absolute,Viewbox=new Rect(0,0,element.ActualWidth,element.ActualHeight)},null,new Rect(0,0,element.ActualWidth,element.ActualHeight));
                }
                bmp.Render(visual);
                var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(bmp));
                using var f=File.Create(Path.Combine(output,name+".png"));enc.Save(f);
            }
            void CheckClientMargin(string label){
                var shell=Named<Grid>("ShellRoot");var bounds=shell.TransformToAncestor(root).TransformBounds(new Rect(0,0,shell.ActualWidth,shell.ActualHeight));
                Check(Math.Abs(root.ActualWidth-bounds.Right-12)<=1 && Math.Abs(bounds.Left-12)<=1,"client shell horizontal margin "+label);
                var sc=Named<ScrollViewer>("ContentScroll");var sb=sc.TransformToAncestor(shell).TransformBounds(new Rect(0,0,sc.ActualWidth,sc.ActualHeight));
                Check(sb.Right<=shell.ActualWidth+1,"content scroll stays inside shell "+label);
            }
            void Snapshot(string name,bool bottom=false,double scale=1){
                if(bottom)scroll.ScrollToEnd();else scroll.ScrollToHome();
                Pump(w);
                RenderVisual(root,name,scale);
            }
            Check(Named<Border>("HomePage").IsVisible&&!Named<Border>("ThemePage").IsVisible,"home page initially selected");
            Go("NavTheme");
            Mode("ModeDark");
            var button=Btn("Переключить тему");button.ApplyTemplate();Pump(w);
            var border=button.Template.FindName("Shell",button) as Border;
            Check(border is not null && border.CornerRadius.TopLeft==10,"actual Aura Nexus rounded button template");
            Check(button.MinHeight>=36,"button minimum target height");
            Check(Named<TextBox>("StartText").Background is SolidColorBrush fieldDark && fieldDark.Color==Color.FromRgb(16,17,28),"dark field background resource");
            Check(((SolidColorBrush)w.Resources["Bg"]).Color==Color.FromRgb(16,17,28),"dark theme resource");
            var contrastReport=new List<string>();
            void CheckPalette(string mode){
                double L(Color color){
                    double Lin(byte b){double n=b/255.0;return n<=.04045?n/12.92:Math.Pow((n+.055)/1.055,2.4);}
                    return .2126*Lin(color.R)+.7152*Lin(color.G)+.0722*Lin(color.B);
                }
                foreach(var pair in new[]{("Fg","Bg"),("Fg","Surface"),("Muted","Bg"),("Muted","Surface"),("AccentText","Accent"),("ErrorFg","Bg"),("ErrorFg","Surface"),("DangerText","Danger")}){
                    double a=L(((SolidColorBrush)w.Resources[pair.Item1]).Color),b=L(((SolidColorBrush)w.Resources[pair.Item2]).Color);
                    double ratio=(Math.Max(a,b)+.05)/(Math.Min(a,b)+.05);
                    contrastReport.Add($"{mode} {pair.Item1}/{pair.Item2} {ratio:F3}");
                    Check(ratio>=4.5,$"{mode} {pair.Item1}/{pair.Item2} palette contrast >=4.5");
                }
                foreach(var pair in new[]{("ControlBorder","Bg"),("ControlBorder","Surface"),("Focus","Bg"),("Focus","Surface"),("Danger","Bg"),("Danger","Surface")}){
                    double a=L(((SolidColorBrush)w.Resources[pair.Item1]).Color),b=L(((SolidColorBrush)w.Resources[pair.Item2]).Color);
                    double ratio=(Math.Max(a,b)+.05)/(Math.Min(a,b)+.05);
                    contrastReport.Add($"{mode} {pair.Item1}/{pair.Item2} {ratio:F3}");
                    Check(ratio>=3,$"{mode} {pair.Item1}/{pair.Item2} control contrast >=3");
                }
            }
            CheckPalette("dark");
            var field=Named<TextBox>("StartText");field.ApplyTemplate();Pump(w);
            Check(field.Template.FindName("FieldShell",field) is Border {CornerRadius.TopLeft:8},"rounded theme-aware text field");
            Snapshot("desktop-dark-theme");
            CheckClientMargin("wide");
            // PrintWindow captures this test window only, not the runner desktop.
            // A failed or uniform capture is reported explicitly, never substituted with a render.
            var nativeEvidence=new List<object>();
            void NativeShot(string name){
                Pump(w);
                var result=TryNativeWindow(w,Path.Combine(output,name+".png"));
                nativeEvidence.Add(new{name,result});
                File.WriteAllText(Path.Combine(output,"desktop-native-capture.json"),System.Text.Json.JsonSerializer.Serialize(nativeEvidence));
            }

            Go("NavHome");Check(Status("HomeHealthStatus")=="Канал остановлен"&&Status("HealthStatus")=="Канал остановлен"&&!Named<Button>("StopHealthButton").IsEnabled,"overview and tools reflect default disabled channel");Snapshot("desktop-dark-top");Snapshot("desktop-dark-top-render2x",false,2);NativeShot("desktop-native-dark-wide");
            Click(Named<Button>("HomeChannelButton"));Check(Status("HomeHealthStatus").Contains("запущен"),"overview starts real local channel");Snapshot("desktop-home-channel-active");Click(Named<Button>("HomeChannelButton"));Check(Status("HomeHealthStatus").Contains("остановлен"),"overview stops real local channel");
            Go("NavTools");Snapshot("desktop-dark-tools",true);
            var scope=Named<ComboBox>("CaptureScope");scope.ApplyTemplate();Pump(w);
            Check(scope.Background is SolidColorBrush scopeBg&&scopeBg.Color==Color.FromRgb(16,17,28),"capture selector dark resource");
            Check(scope.Template.FindName("PART_Popup",scope) is System.Windows.Controls.Primitives.Popup,"capture selector native popup retained");
            scope.IsDropDownOpen=true;Pump(w);
            Check(scope.IsDropDownOpen&&scope.Template.FindName("PART_Popup",scope) is System.Windows.Controls.Primitives.Popup {IsOpen:true},"actual capture selector popup opens");
            var popup=(System.Windows.Controls.Primitives.Popup)scope.Template.FindName("PART_Popup",scope);if(popup.Child is FrameworkElement popupVisual)RenderVisual(popupVisual,"desktop-dark-selector-popup",2);
            scope.SelectedIndex=1;scope.IsDropDownOpen=false;Pump(w);
            Check(scope.SelectedIndex==1&&!scope.IsDropDownOpen,"capture selection preserved after closing popup");
            scope.SelectedIndex=0;
            Go("NavHotkeys");Snapshot("desktop-dark-bindings",true);
            Go("NavTheme");
            Mode("ModeLight");
            Check(((SolidColorBrush)w.Resources["Bg"]).Color==Color.FromRgb(238,240,247),"light theme resource");
            Check(Named<TextBox>("StartText").Background is SolidColorBrush fieldLight && fieldLight.Color==Color.FromRgb(238,240,247),"light field background resource");
            CheckPalette("light");
            File.WriteAllLines(Path.Combine(output,"desktop-contrast.txt"),contrastReport);
            Check(Btn("Остановить всё").Background is SolidColorBrush lightDanger&&lightDanger.Color==Color.FromRgb(164,44,73),"light emergency stop has distinct semantic fill");
            Snapshot("desktop-light-theme");
            Go("NavHome");Snapshot("desktop-light-top");Snapshot("desktop-light-top-render2x",false,2);
            Go("NavTools");Check(scope.Background is SolidColorBrush scopeLight&&scopeLight.Color==Color.FromRgb(238,240,247),"capture selector light resource");Snapshot("desktop-light-tools",true);
            scope.IsDropDownOpen=true;Pump(w);if(popup.Child is FrameworkElement lightPopup)RenderVisual(lightPopup,"desktop-light-selector-popup",2);scope.IsDropDownOpen=false;Pump(w);
            Go("NavHotkeys");Snapshot("desktop-light-bindings",true);
            Go("NavTheme");
            Click(Btn("Переключить тему"));Check(Status("StatusText").Contains("Тёмная"),"theme toggle");
            Mode("ModeSystem");Check(Status("StatusText").Contains("Системная"),"system theme");
            Named<TextBox>("StartText").Text="08:00";Named<TextBox>("EndText").Text="08:00";
            Check(!Named<Button>("SaveScheduleButton").IsEnabled&&Status("MessageText").Contains("разные"),"invalid schedule rejected before saving");
            Snapshot("desktop-invalid-schedule");
            Named<TextBox>("StartText").Text="22:00";Named<TextBox>("EndText").Text="06:00";
            Check(Named<Button>("SaveScheduleButton").IsEnabled,"valid schedule can be saved");
            Click(Btn("Сохранить расписание"));Check(Status("StatusText").Contains("По времени")&&Status("MessageText").Contains("сохранены")&&Named<RadioButton>("ModeSchedule").IsChecked==true,"overnight schedule saved and selected");
            Snapshot("desktop-schedule");
            Mode("ModeDark");
            Go("NavTools");
            Click(Desc<Button>(root).Single(b=>Equals(b.Content,"Диагностика")&&b.Tag==null));
            WaitUntil(w,()=>Named<Border>("DiagnosticCard").IsVisible,"diagnostic queue completion");
            Check(Status("DiagnosticOs").Length>0&&Status("DiagnosticArch").Length>0&&int.TryParse(Status("DiagnosticCpu"),out int processors)&&processors>0,"actual structured local system diagnostics");
            Snapshot("desktop-diagnostics",true);
            Check(Status("HealthStatus").Contains("остановлен")&&Named<TextBox>("HealthEndpoint").Text==""&&!Named<Button>("StopHealthButton").IsEnabled,"health IPC remains stopped after overview test");
            Click(Btn("Запустить канал"));
            Check(Status("HealthStatus").Contains("запущен")&&Status("HomeHealthStatus")==Status("HealthStatus"),"explicit local health start and real overview state");
            Check(Named<TextBox>("HealthEndpoint").Visibility==Visibility.Collapsed&&Named<TextBox>("HealthEndpoint").Text=="","local endpoint hidden by default");
            Click(Btn("Показать адрес"));
            string endpoint=Named<TextBox>("HealthEndpoint").Text;
            Check(endpoint.StartsWith("H1R0-Bridge-health-"),"ephemeral endpoint visible");
            var ping=Task.Run(async()=>{
                using var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(5));
                using var client=new System.IO.Pipes.NamedPipeClientStream(".",endpoint,System.IO.Pipes.PipeDirection.InOut,System.IO.Pipes.PipeOptions.Asynchronous|System.IO.Pipes.PipeOptions.CurrentUserOnly);
                await client.ConnectAsync(deadline.Token);
                await Bridge.Core.Ipc.HealthPipe.WriteFrameAsync(client,"""{"v":1,"op":"health"}"""u8.ToArray(),deadline.Token);
                return System.Text.Encoding.UTF8.GetString(await Bridge.Core.Ipc.HealthPipe.ReadFrameAsync(client,deadline.Token));
            });
            WaitUntil(w,()=>ping.IsCompleted,"actual desktop health pipe response");
            Check(ping.GetAwaiter().GetResult().Contains("health-only"),"desktop host responds over actual pipe");
            Click(Btn("Скрыть адрес"));Check(Named<TextBox>("HealthEndpoint").Text==""&&Named<TextBox>("HealthEndpoint").Visibility==Visibility.Collapsed,"explicit hide clears endpoint field");
            Snapshot("desktop-ipc-active",true);
            Click(Btn("Остановить канал"));
            Check(Status("HealthStatus").Contains("остановлен")&&Named<TextBox>("HealthEndpoint").Text==""&&Status("HomeHealthStatus")==Status("HealthStatus"),"explicit stop clears IPC endpoint and overview");
            Snapshot("desktop-ipc-stopped",true);
            Click(Btn("Запустить канал"));
            Check(Status("HealthStatus").Contains("запущен"),"IPC may be explicitly restarted");

            var diagnosticButton=Desc<Button>(root).Single(b=>Equals(b.Content,"Диагностика")&&b.Tag==null);
            // Raise without pumping to keep the async completion on the dispatcher queue.
            diagnosticButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent,diagnosticButton));
            var stopButton=Btn("Остановить всё");
            stopButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent,stopButton));
            WaitUntil(w,()=> !(bool)typeof(MainWindow).GetField("diagnosticBusy",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic)!.GetValue(w)!,"stopped diagnostics settled");
            Check(Status("ToolStatus").Contains("остановлена")&&Named<Border>("DiagnosticCard").Visibility==Visibility.Collapsed,"stop status survives queued diagnostic completion and clears result");
            Check(Status("HealthStatus").Contains("остановлен")&&Named<TextBox>("HealthEndpoint").Text=="","emergency stop also closes health host");
            Snapshot("desktop-diagnostic-stop",true);
            Named<ComboBox>("CaptureScope").SelectedIndex=1;Pump(w);
            Check(Named<ComboBox>("CaptureScope").SelectedIndex==1,"capture scope UI selected");
            Click(Btn("Запустить канал"));
            Named<CheckBox>("GamingCheck").IsChecked=true;Pump(w);
            var gaming=Named<CheckBox>("GamingCheck");gaming.ApplyTemplate();Pump(w);
            Check(gaming.Template.FindName("CheckMark",gaming) is System.Windows.Shapes.Path {Visibility:Visibility.Visible},"themed checkbox has checked mark");
            Check(!Named<Button>("StartHealthButton").IsEnabled&&Status("HealthStatus").Contains("игровом"),"game mode revokes local channel and blocks restart");
            Check(!Named<Button>("CaptureButton").IsEnabled&&!Named<ComboBox>("CaptureScope").IsEnabled&&!Named<Button>("HomeChannelButton").IsEnabled&&Status("ToolStatus").Contains("заблокирован"),"gaming blocks screenshot controls and overview channel and explains reason");
            Check(!w.DecorativeMotionEnabled&&Status("MotionStatus").Contains("отключено"),"gaming immediately disables decorative motion");
            Click(Btn("Сохранить скриншот"));Check(Status("ToolStatus").Contains("заблокирован"),"gaming handler still rejects synthetic click");
            Snapshot("desktop-gaming-block",true);
            Named<CheckBox>("GamingCheck").IsChecked=false;
            Go("NavHotkeys");
            Click(Btn("Вызов окна"));Check(Status("HotkeyStatus").Contains("наблюдение"),"hotkey recording requires explicit observation");
            Click(Btn("Сбросить сочетания"));
            var rows=Named<StackPanel>("BindingRows");var labels=Desc<TextBlock>(rows).Select(x=>x.Text).ToArray();
            Check(rows.Children.Count==3&&labels.Contains("Вызов окна")&&labels.Contains("Аварийная остановка"),"localized binding rows");
            Check(labels.Contains("Лев. Ctrl")&&labels.Contains("Лев. Alt")&&labels.Contains("H")&&labels.Contains("Esc")&&!labels.Any(x=>x.Contains("show:")),"localized physical keycaps");
            Check(Desc<Border>(rows).Count()>=9&&labels.Count(x=>x=="+")==6,"actual grouped keycap borders and chord separators");
            Check(Btn("Остановить всё").Background is SolidColorBrush danger&&danger.Color==((SolidColorBrush)w.Resources["Danger"]).Color,"distinct emergency stop color");
            Snapshot("desktop-bindings",true);
            Click(Btn("Остановить всё"));Check(Status("ToolStatus").Contains("остановлена")&&Named<CheckBox>("HotkeyCheck").IsChecked!=true,"emergency stop state");
            Snapshot("desktop-stopped",true);
            w.Width=500;w.Height=440;Pump(w);CheckClientMargin("500 DIP");
            Go("NavHome");Snapshot("desktop-narrow-home");NativeShot("desktop-native-dark-narrow");
            Go("NavTheme");Snapshot("desktop-narrow-theme-top");Snapshot("desktop-narrow-theme",true);
            Go("NavTools");Snapshot("desktop-narrow-tools-top");Snapshot("desktop-narrow-tools",true);
            Go("NavHotkeys");Snapshot("desktop-narrow-bindings-top");Snapshot("desktop-narrow-bindings",true);
            Check(scroll.ScrollableHeight>0&&scroll.VerticalOffset>0,"narrow page scroll reaches lower controls");
            var bar=Desc<System.Windows.Controls.Primitives.ScrollBar>(scroll).FirstOrDefault(b=>b.IsVisible);
            Check(bar!=null&&bar.Template.FindName("PART_Track",bar)!=null,"actual themed vertical scroll track");
            Check(Named<RadioButton>("NavHotkeys").IsVisible&&Btn("Остановить всё").IsVisible,"persistent stop and navigation at minimum size");
            var hotkey=Named<CheckBox>("HotkeyCheck");
            var hotkeyLabel=hotkey.Template.FindName("CheckLabel",hotkey) as TextBlock;
            Check(hotkeyLabel is {TextWrapping:TextWrapping.Wrap} && hotkeyLabel.Text==hotkey.Content.ToString(),"narrow checkbox renders entire label with wrapping");
            foreach(var name in new[]{"NavHome","NavTools","NavHotkeys","NavTheme"}){
                var nav=Named<RadioButton>(name);var label=nav.Template.FindName("NavLabel",nav) as TextBlock;
                Check(nav.FontSize==13 && label is {TextWrapping:TextWrapping.Wrap} && label.Text==nav.Content.ToString(),"uniform navigation label "+name);
            }
            var stopRecord=Named<Button>("RecordStopButton");
            Check(stopRecord.Content.ToString()!.StartsWith("Записать:") && !Equals(stopRecord.Background,Btn("Остановить всё").Background),"record stop is not emergency action");
            Go("NavTheme");Mode("ModeLight");Go("NavHotkeys");Snapshot("desktop-light-narrow-bindings-top");Snapshot("desktop-light-narrow-bindings",true);Go("NavTheme");Mode("ModeDark");
            Go("NavTheme");
            Named<ComboBox>("MotionSelector").SelectedIndex=2;Pump(w);
            Named<ComboBox>("EffectsSelector").SelectedIndex=2;Pump(w);
            Check(!w.DecorativeMotionEnabled&&!w.ControlFeedbackEnabled&&w.ControlFeedbackDurationMs(false)==0&&Status("MotionStatus").Contains("отключено"),"explicit Off disables desktop decorative motion and feedback");
            Check(Named<System.Windows.Shapes.Ellipse>("HealthRing").Opacity==1,"Pulse intensity changes actual ring");
            Snapshot("desktop-motion-off",true);
            Named<ComboBox>("MotionSelector").SelectedIndex=1;Pump(w);
            Check(!w.DecorativeMotionEnabled,"Reduced disables desktop spatial motion");
            Check(w.ControlFeedbackEnabled==SystemParameters.ClientAreaAnimation && w.ControlFeedbackDurationMs(false)==(SystemParameters.ClientAreaAnimation?120:0),"Reduced uses bounded opacity feedback, respecting OS settings");
            Check(!SystemParameters.ClientAreaAnimation||Status("MotionStatus").Contains("прозрачности"),"Reduced has distinct status");
            Snapshot("desktop-motion-reduced",true);
            Named<ComboBox>("EffectsSelector").SelectedIndex=0;Pump(w);
            Check(Named<System.Windows.Shapes.Ellipse>("HealthRing").Opacity==.35,"Soft intensity changes actual ring");
            // CompositionTarget reports actual WPF render callbacks. No artificial frames.
            Named<ComboBox>("MotionSelector").SelectedIndex=0;Pump(w);
            var frameTimes=new List<double>();
            EventHandler handler=(_,e)=>{if(e is RenderingEventArgs frame){double ms=frame.RenderingTime.TotalMilliseconds;if(frameTimes.Count==0||ms>frameTimes[^1])frameTimes.Add(ms);}};
            CompositionTarget.Rendering+=handler;
            try{for(int i=0;i<20;i++){Go(i%2==0?"NavHome":"NavTheme");System.Threading.Thread.Sleep(12);Pump(w);}}
            finally{CompositionTarget.Rendering-=handler;}
            var intervals=frameTimes.Zip(frameTimes.Skip(1),(a,b)=>b-a).ToArray();
            File.WriteAllText(Path.Combine(output,"desktop-render-trace.json"),System.Text.Json.JsonSerializer.Serialize(new{scope="WPF CI CompositionTarget.Rendering callbacks, not physical DWM or performance acceptance",samples_ms=intervals,system_motion=w.DecorativeMotionEnabled}));
            // Sample actual animated WPF properties against a monotonic clock.
            // These are CI callbacks, not physical display frame presentation.
            var motionModes=new List<object>();
            foreach(int mode in new[]{0,1,2}){
                Go("NavTheme");Named<ComboBox>("MotionSelector").SelectedIndex=mode;Pump(w);
                var nav=Named<RadioButton>("NavHome");
                var samples=new List<object>();var timer=System.Diagnostics.Stopwatch.StartNew();
                void Sample(){
                    var transform=Named<Border>("HomePage").RenderTransform.Value;
                    var feedback=nav.Template.FindName("Feedback",nav) as Border;
                    samples.Add(new{ms=timer.Elapsed.TotalMilliseconds,offsetY=transform.OffsetY,opacity=feedback?.Opacity});
                }
                Sample();
                // Real WPF routed input event, synthetic CI source; not hardware input.
                nav.RaiseEvent(new System.Windows.Input.MouseEventArgs(System.Windows.Input.Mouse.PrimaryDevice,Environment.TickCount){RoutedEvent=System.Windows.Input.Mouse.MouseEnterEvent});
                Go("NavHome");Sample();
                while(timer.ElapsedMilliseconds<250){System.Threading.Thread.Sleep(12);Pump(w);Sample();}
                motionModes.Add(new{mode,systemMotion=SystemParameters.ClientAreaAnimation,samples});
                if(mode!=0||!SystemParameters.ClientAreaAnimation)Check(Named<Border>("HomePage").RenderTransform.Value.OffsetY==0,"no spatial page motion in mode "+mode);
                Check(samples.Count>=3,"actual WPF timed samples mode "+mode);
            }
            File.WriteAllText(Path.Combine(output,"desktop-motion-modes-trace.json"),System.Text.Json.JsonSerializer.Serialize(new{scope="Timed actual WPF property samples with synthetic routed input; not DWM or physical FPS",modes=motionModes}));
            Go("NavTheme");Named<ComboBox>("MotionSelector").SelectedIndex=1;Pump(w);
            w.Close();w=null;
            w=new MainWindow();w.Show();Pump(w);
            Check(((TextBlock)w.FindName("StatusText")).Text.Contains("Тёмная"),"theme persisted across actual window recreation");
            Check(Named<ComboBox>("MotionSelector").SelectedIndex==1&&Named<ComboBox>("EffectsSelector").SelectedIndex==0,"motion preferences persisted across window recreation");
            File.WriteAllLines(Path.Combine(output,"desktop-results.txt"),checks.Prepend("Real WPF visual-tree render, separate popup visual and 2x rasterization on Windows CI. Native PrintWindow attempts are separately recorded, not physical DPI, physical input, DWM performance or file/ADB dialog evidence."));
            Console.WriteLine("WPF checks passed: "+checks.Count);
            return 0;
        }catch(Exception e){Console.Error.WriteLine(e);return 1;}
        finally{w?.Close();app.Shutdown();}
    }
    [StructLayout(LayoutKind.Sequential)] private struct NativeRect { public int Left,Top,Right,Bottom; }
    [DllImport("user32.dll")] private static extern bool GetWindowRect(nint hwnd,out NativeRect rect);
    [DllImport("user32.dll")] private static extern nint GetDC(nint hwnd);
    [DllImport("user32.dll")] private static extern int ReleaseDC(nint hwnd,nint dc);
    [DllImport("user32.dll")] private static extern bool PrintWindow(nint hwnd,nint dc,uint flags);
    [DllImport("gdi32.dll")] private static extern nint CreateCompatibleDC(nint dc);
    [DllImport("gdi32.dll")] private static extern nint CreateCompatibleBitmap(nint dc,int width,int height);
    [DllImport("gdi32.dll")] private static extern nint SelectObject(nint dc,nint obj);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(nint obj);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(nint dc);
    static string TryNativeWindow(Window w,string file){
        nint hwnd=new WindowInteropHelper(w).Handle;
        if(hwnd==0||!GetWindowRect(hwnd,out var rect))return "NOT TESTED: no window bounds";
        int width=rect.Right-rect.Left,height=rect.Bottom-rect.Top;
        if(width<1||height<1||width>4096||height>4096)return "NOT TESTED: invalid bounds";
        nint dc=0,mem=0,bmp=0,old=0;
        try{
            dc=GetDC(hwnd);if(dc==0)return "NOT TESTED: no device context";
            mem=CreateCompatibleDC(dc);bmp=CreateCompatibleBitmap(dc,width,height);
            if(mem==0||bmp==0)return "NOT TESTED: GDI allocation failed";
            old=SelectObject(mem,bmp);if(old==0||old==(nint)(-1))return "NOT TESTED: GDI selection failed";
            if(!PrintWindow(hwnd,mem,2))return "NOT TESTED: PrintWindow failed";
            var src=Imaging.CreateBitmapSourceFromHBitmap(bmp,0,Int32Rect.Empty,BitmapSizeOptions.FromEmptyOptions());
            var image=new FormatConvertedBitmap(src,PixelFormats.Bgr32,null,0);
            byte[] pixels=new byte[width*height*4];image.CopyPixels(pixels,width*4,0);
            // Reject uniform blank surfaces; visual inspection is still required.
            int first=pixels[0]|(pixels[1]<<8)|(pixels[2]<<16);int different=0;
            for(int i=0;i<pixels.Length;i+=4)if((pixels[i]|(pixels[i+1]<<8)|(pixels[i+2]<<16))!=first)different++;
            if(different<width*height/100)return "NOT TESTED: uniform native capture";
            var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(image));using var output=File.Create(file);enc.Save(output);
            return "Captured by PrintWindow on Windows CI; physical DPI and DWM timing NOT TESTED";
        }catch(Exception e){return "NOT TESTED: "+e.GetType().Name;}
        finally{if(mem!=0&&old!=0&&old!=(nint)(-1))SelectObject(mem,old);if(bmp!=0)DeleteObject(bmp);if(mem!=0)DeleteDC(mem);if(dc!=0)ReleaseDC(hwnd,dc);}
    }
    static void WaitUntil(Window w,Func<bool> condition,string name)
    {
        var clock=System.Diagnostics.Stopwatch.StartNew();
        while(!condition()&&clock.Elapsed<TimeSpan.FromSeconds(5)){Pump(w);System.Threading.Thread.Sleep(5);}
        if(!condition())throw new TimeoutException(name);
    }
    static void Pump(Window w){w.UpdateLayout();w.Dispatcher.Invoke(()=>{},DispatcherPriority.ApplicationIdle);w.UpdateLayout();}
}
