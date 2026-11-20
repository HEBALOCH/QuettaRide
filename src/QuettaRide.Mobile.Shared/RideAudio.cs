using Android.Content;
using Android.Media;
using Android.Provider;

namespace QuettaRide.Mobile;

internal enum RideCue { Tap, Confirm, Cancel }

public partial class Home
{
    void SoundPreference()
    {
        string title = L("App sounds", "ایپ کی آوازیں");
        var toggle = new Switch { IsToggled = RideAudio.Enabled, MinimumHeightRequest = 48 };
        SemanticProperties.SetDescription(toggle, title);
        toggle.Toggled += (_, e) =>
        {
            RideAudio.Enabled = e.Value;
            if (e.Value) RideAudio.Play(RideCue.Confirm);
        };
        var row = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) } };
        row.Add(Copy(title, 16, true));
        row.Add(toggle, 1);
        Body.Add(Panel(row, 10));
    }
}

internal static class RideAudio
{
    static SoundPool? pool;
    static AudioManager? audio;
    static readonly int[] samples = new int[3];
    static readonly HashSet<int> ready = [];
    static long lastCue;
    static bool active;
    const string PreferenceKey = "ride.interface-sounds";

    public static bool Enabled
    {
        get => Preferences.Get(PreferenceKey, true);
        set => Preferences.Set(PreferenceKey, value);
    }

    public static void Configure()
    {
        Microsoft.Maui.Handlers.ButtonHandler.Mapper.AppendToMapping("RideClick", (handler, view) =>
        {
            if (view is not Button button) return;
            handler.PlatformView.SoundEffectsEnabled = false;
            button.Clicked -= OnClick;
            button.Clicked += OnClick;
        });
    }

    static void OnClick(object? sender, EventArgs args) => Play(RideCue.Tap);

    public static void Activate()
    {
        active = true;
        if (pool != null) return;
        var context = Android.App.Application.Context;
        audio = context.GetSystemService(Context.AudioService) as AudioManager;
        using var attributesBuilder = new AudioAttributes.Builder();
        using var attributes = attributesBuilder.SetUsage(AudioUsageKind.AssistanceSonification)!
            .SetContentType(AudioContentType.Sonification)!.Build();
        using var builder = new SoundPool.Builder();
        pool = builder.SetMaxStreams(2)!.SetAudioAttributes(attributes)!.Build();
        if (pool == null) return;
        pool.LoadComplete += Loaded;
        samples[(int)RideCue.Tap] = pool.Load(context, Resource.Raw.qr_tap, 1);
        samples[(int)RideCue.Confirm] = pool.Load(context, Resource.Raw.qr_confirm, 1);
        samples[(int)RideCue.Cancel] = pool.Load(context, Resource.Raw.qr_cancel, 1);
    }

    static void Loaded(object? sender, SoundPool.LoadCompleteEventArgs args)
    {
        if (ReferenceEquals(sender, pool) && args.Status == 0) ready.Add(args.SampleId);
    }

    public static void Deactivate() => active = false;

    public static void Release()
    {
        active = false;
        if (pool == null) return;
        pool.LoadComplete -= Loaded;
        pool.Release();
        pool.Dispose();
        pool = null;
        ready.Clear();
    }

    public static void Play(RideCue cue)
    {
        if (!active || !Enabled || pool == null || audio?.RingerMode != RingerMode.Normal) return;
        var id = samples[(int)cue];
        if (!ready.Contains(id) || Settings.System.GetInt(Android.App.Application.Context.ContentResolver,
                Settings.System.SoundEffectsEnabled, 1) == 0) return;
        long now = Environment.TickCount64;
        if (cue == RideCue.Tap && now - lastCue < 110) return;
        lastCue = now;
        float gain = cue == RideCue.Tap ? .48f : .65f;
        pool.Play(id, gain, gain, 1, 0, 1f);
    }
}
