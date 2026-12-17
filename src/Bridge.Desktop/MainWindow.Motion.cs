using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Bridge.Desktop;

public partial class MainWindow
{
    private bool applyingMotion;
    private long motionGeneration;
    private readonly Dictionary<Border,long> feedbackAnimations=new();
    private TranslateTransform? pageMotion;
    private FrameworkElement? pageMotionTarget;
    private bool SystemMotionAllowed => SystemParameters.ClientAreaAnimation && GamingCheck?.IsChecked!=true;
    public bool DecorativeMotionEnabled => settings.Motion==BridgeMotionMode.Full && SystemMotionAllowed;
    public bool ControlFeedbackEnabled => settings.Motion!=BridgeMotionMode.Off && SystemMotionAllowed;
    public int ControlFeedbackDurationMs(bool pressed) => !ControlFeedbackEnabled?0:settings.Motion==BridgeMotionMode.Reduced||pressed?AuraMotion.FastMs:AuraMotion.ControlMs;
    private void ApplyMotionPreferences()
    {
        if(MotionSelector==null||EffectsSelector==null||MotionStatus==null)return;
        applyingMotion=true;
        try{
            MotionSelector.SelectedIndex=(int)settings.Motion;
            EffectsSelector.SelectedIndex=(int)settings.Intensity;
            if(HealthRing!=null)HealthRing.Opacity=settings.Intensity switch {BridgeVisualIntensity.Soft=>.35,BridgeVisualIntensity.Pulse=>1,_=>.65};
            MotionStatus.Text= !SystemMotionAllowed?"Декоративное движение отключено системой или игровым режимом.":settings.Motion==BridgeMotionMode.Off?"Декоративное движение отключено настройкой.":settings.Motion==BridgeMotionMode.Reduced?"Только короткий отклик прозрачности, без перемещения.":"Короткие эффекты включены. Остановка всегда мгновенная.";
            if(!ControlFeedbackEnabled)CancelDecorativeMotion();
        }finally{applyingMotion=false;}
    }
    private void MotionPreferenceChanged(object sender,SelectionChangedEventArgs e)
    {
        if(applyingMotion||MotionSelector==null||EffectsSelector==null||MotionSelector.SelectedIndex<0||EffectsSelector.SelectedIndex<0)return;
        var motion=(BridgeMotionMode)MotionSelector.SelectedIndex;var intensity=(BridgeVisualIntensity)EffectsSelector.SelectedIndex;
        if(!Enum.IsDefined(motion)||!Enum.IsDefined(intensity))return;
        if(settings.Motion!=motion||settings.Intensity!=intensity){CancelDecorativeMotion();Persist(settings with {Motion=motion,Intensity=intensity});}
    }
    private void SystemMotionChanged(object? sender,PropertyChangedEventArgs e)
    {
        if(e.PropertyName==nameof(SystemParameters.ClientAreaAnimation)&&!closing)Dispatcher.InvokeAsync(ApplyMotionPreferences);
    }
    private void ControlMotion(object sender,RoutedEventArgs e)
    {
        if(!ControlFeedbackEnabled||sender is not Control control||!control.IsEnabled||!control.IsVisible)return;
        if(ReferenceEquals(control,EmergencyStopButton)||ReferenceEquals(control,StopHealthButton)||ReferenceEquals(control,GamingCheck)||(ReferenceEquals(control,HomeChannelButton)&&healthHost!=null))return;
        if(control.Template?.FindName("Feedback",control) is not Border feedback)return;
        long generation=++motionGeneration;feedbackAnimations[feedback]=generation;
        double strength=settings.Intensity switch {BridgeVisualIntensity.Soft=>.06,BridgeVisualIntensity.Pulse=>.14,_=>.10};
        double target=(double)feedback.GetAnimationBaseValue(OpacityProperty);
        var a=new DoubleAnimation(Math.Max(feedback.Opacity,strength),target,new Duration(TimeSpan.FromMilliseconds(ControlFeedbackDurationMs(e is MouseButtonEventArgs)))){EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut},FillBehavior=FillBehavior.Stop};
        a.Completed+=(_,_)=>{if(feedbackAnimations.TryGetValue(feedback,out long current)&&current==generation){feedback.BeginAnimation(OpacityProperty,null);feedbackAnimations.Remove(feedback);}};
        feedback.BeginAnimation(OpacityProperty,a,HandoffBehavior.SnapshotAndReplace);
    }
    private void AnimatePage(FrameworkElement target)
    {
        if(pageMotion!=null)pageMotion.BeginAnimation(TranslateTransform.YProperty,null);
        if(pageMotionTarget!=null)pageMotionTarget.RenderTransform=Transform.Identity;
        pageMotion=null;pageMotionTarget=null;
        if(!DecorativeMotionEnabled)return;
        var transform=new TranslateTransform();target.RenderTransform=transform;pageMotion=transform;pageMotionTarget=target;
        transform.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(3,0,new Duration(TimeSpan.FromMilliseconds(AuraMotion.ControlMs))){EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut},FillBehavior=FillBehavior.Stop});
    }
    private void SetHealthVisual(bool active)
    {
        if(HealthRing==null||HomeOrb==null)return;
        HealthRing.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty,active?"Success":"Accent");
        if(HomeOrb.RenderTransform is not ScaleTransform scale)return;
        scale.BeginAnimation(ScaleTransform.ScaleXProperty,null);scale.BeginAnimation(ScaleTransform.ScaleYProperty,null);
        // This is a local health-host start, not a ChatGPT connection.
        if(!active||!DecorativeMotionEnabled||!HomeOrb.IsVisible)return;
        double max=settings.Intensity switch {BridgeVisualIntensity.Soft=>1.025,BridgeVisualIntensity.Pulse=>1.065,_=>1.045};
        DoubleAnimationUsingKeyFrames Pulse(){var a=new DoubleAnimationUsingKeyFrames{Duration=new Duration(TimeSpan.FromMilliseconds(AuraMotion.ConnectedMs)),FillBehavior=FillBehavior.Stop};a.KeyFrames.Add(new LinearDoubleKeyFrame(1,KeyTime.FromPercent(0)));a.KeyFrames.Add(new EasingDoubleKeyFrame(max,KeyTime.FromPercent(.55),new CubicEase{EasingMode=EasingMode.EaseOut}));a.KeyFrames.Add(new LinearDoubleKeyFrame(1,KeyTime.FromPercent(1)));return a;}
        scale.BeginAnimation(ScaleTransform.ScaleXProperty,Pulse());scale.BeginAnimation(ScaleTransform.ScaleYProperty,Pulse());
    }
    private void CancelDecorativeMotion()
    {
        foreach(var element in feedbackAnimations.Keys.ToArray())element.BeginAnimation(OpacityProperty,null);
        feedbackAnimations.Clear();
        pageMotion?.BeginAnimation(TranslateTransform.YProperty,null);
        if(pageMotionTarget!=null)pageMotionTarget.RenderTransform=Transform.Identity;
        pageMotion=null;pageMotionTarget=null;
        if(HomeOrb?.RenderTransform is ScaleTransform scale){scale.BeginAnimation(ScaleTransform.ScaleXProperty,null);scale.BeginAnimation(ScaleTransform.ScaleYProperty,null);}
    }
    private void SetBusy(bool busy){if(BusyIndicator!=null)BusyIndicator.Visibility=busy?Visibility.Visible:Visibility.Collapsed;}
    [DllImport("dwmapi.dll")]private static extern int DwmSetWindowAttribute(nint hwnd,int attribute,ref int value,int size);
    private void ApplyNativeCaption(bool dark)
    {
        if(!OperatingSystem.IsWindowsVersionAtLeast(10,0,17763))return;
        nint handle=new WindowInteropHelper(this).Handle;if(handle==0)return;
        int value=dark?1:0;
        try{if(DwmSetWindowAttribute(handle,20,ref value,sizeof(int))!=0)DwmSetWindowAttribute(handle,19,ref value,sizeof(int));}
        catch(DllNotFoundException){}catch(EntryPointNotFoundException){}
    }
}
