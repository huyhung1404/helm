using Android.Appwidget;
using Android.Content;
using Android.Content.Res;
using Android.Graphics;
using Android.OS;
using Helm.Core;
using Microsoft.Extensions.DependencyInjection;
using Color = Android.Graphics.Color;
using IntentFilterAttribute = Android.App.IntentFilterAttribute;
using MetaDataAttribute = Android.App.MetaDataAttribute;
using PendingIntent = Android.App.PendingIntent;
using PendingIntentFlags = Android.App.PendingIntentFlags;
using RemoteViews = Android.Widget.RemoteViews;
using ViewStates = Android.Views.ViewStates;

namespace Helm.Modules.Wallet;

/// <summary>
/// The "Hoá đơn" home-screen widget: one bill (pinned from its card on the overview: its name, what it costs, its day
/// and where it stands), or the month's bills, the late ones first.
/// </summary>
[BroadcastReceiver(Label = "Hoá đơn", Exported = false)]
[IntentFilter(new[] { "android.appwidget.action.APPWIDGET_UPDATE" })]
[MetaData("android.appwidget.provider", Resource = "@xml/bill_widget_info")]
public sealed class BillWidgetProvider : AppWidgetProvider
{
    public override void OnUpdate(Context? context, AppWidgetManager? appWidgetManager, int[]? appWidgetIds)
    {
        if (context is null || appWidgetManager is null || appWidgetIds is null) return;
        foreach (var id in appWidgetIds) BillWidgets.Update(context, appWidgetManager, id);
    }

    public override void OnAppWidgetOptionsChanged(Context? context, AppWidgetManager? appWidgetManager, int appWidgetId, Bundle? newOptions)
    {
        if (context is null || appWidgetManager is null) return;
        BillWidgets.Update(context, appWidgetManager, appWidgetId);
    }

    /// <summary>A widget removed: what it showed is forgotten.</summary>
    public override void OnDeleted(Context? context, int[]? appWidgetIds) => WidgetItems.Forget(appWidgetIds);
}

/// <summary>Draws the Bills widgets as one picture each (rows and coloured states), from <see cref="BillWidgetModel"/>.</summary>
internal static class BillWidgets
{
    public const string ItemPrefix = "bill:";

    private const int MaxPixels = 900;

    public static void RefreshAll(Context context)
    {
        var manager = AppWidgetManager.GetInstance(context);
        if (manager is null) return;
        var ids = manager.GetAppWidgetIds(new ComponentName(context, Java.Lang.Class.FromType(typeof(BillWidgetProvider))));
        if (ids is not { Length: > 0 }) return;
        foreach (var id in ids) Update(context, manager, id);
    }

    public static void Update(Context context, AppWidgetManager manager, int widgetId)
    {
        try
        {
            var (width, height) = SizeOf(manager, widgetId);
            var (model, settings, enabled) = Load(widgetId);
            var views = new RemoteViews(context.PackageName, R.Layout(context, "bill_widget"));
            var night = ((context.Resources?.Configuration?.UiMode ?? UiMode.NightNo) & UiMode.NightMask) == UiMode.NightYes;
            var (main, secondary) = settings.WidgetLook.TextColors ?? (night ? (0xFFFFFFFFu, 0xFFC5C5C5u) : (0xFF1A1A1Au, 0xFF5F5F5Fu));

            var bg = R.Id(context, "bill_widget_bg");
            views.SetInt(bg, "setColorFilter", settings.WidgetLook.BackgroundColor is { } solid ? unchecked((int)(solid | 0xFF000000)) : 0);
            views.SetInt(bg, "setImageAlpha", settings.WidgetLook.Alpha);
            var image = R.Id(context, "bill_widget_image");
            var off = R.Id(context, "bill_widget_off");
            views.SetTextColor(off, new Color(unchecked((int)secondary)));
            var showing = enabled && model is { IsEmpty: false };
            views.SetViewVisibility(image, showing ? ViewStates.Visible : ViewStates.Gone);
            views.SetViewVisibility(off, showing ? ViewStates.Gone : ViewStates.Visible);
            views.SetTextViewText(off, !enabled ? "Wallet đang tắt. Mở Helm để bật." : "Chưa có hoá đơn. Chạm để thêm trong Wallet.");
            if (showing)
            {
                var density = context.Resources?.DisplayMetrics?.Density ?? 2f;
                var scale = Math.Min(density, MaxPixels / Math.Max(width, height));
                views.SetImageViewBitmap(image, Draw(model!, width, height, scale, night, main, secondary));
                views.SetContentDescription(image, model!.Description);
            }
            if (Open(context, widgetId, model) is { } open) views.SetOnClickPendingIntent(R.Id(context, "bill_widget_root"), open);
            manager.UpdateAppWidget(widgetId, views);
        }
        catch (Exception ex)
        {
            WalletNotifications.Log(ex, "Could not draw the Bills widget");
        }
    }

    private static uint StateColor(BillStatus status, bool night) =>
        status.IsLate ? 0xFFE5484Du : status.IsPaid ? 0xFF2FA36Bu : night ? 0x33FFFFFFu : 0x1A000000u;

    private static Bitmap Draw(BillWidgetModel model, float widthDp, float heightDp, float scale, bool night, uint main, uint secondary)
    {
        var w = Math.Max(1, (int)(widthDp * scale));
        var h = Math.Max(1, (int)(heightDp * scale));
        var bitmap = Bitmap.CreateBitmap(w, h, Bitmap.Config.Argb8888!)!;
        using var canvas = new Canvas(bitmap);
        using var paint = new Paint(PaintFlags.AntiAlias);
        var pad = 14 * scale;
        var accent = WalletWidgetModel.ColorOf(WalletWidgetModel.BalanceColor, night);
        paint.SetTypeface(Typeface.Create(Typeface.SansSerif, TypefaceStyle.Bold));

        void Text(string text, float x, float y, float size, uint color, bool bold, float room, Paint.Align? align = null)
        {
            paint.TextSize = size * scale;
            paint.Color = new Color(unchecked((int)color));
            paint.SetTypeface(Typeface.Create(Typeface.SansSerif, bold ? TypefaceStyle.Bold : TypefaceStyle.Normal));
            paint.TextAlign = align ?? Paint.Align.Left;
            canvas.DrawText(Fit(paint, text, room), x, y, paint);
            paint.TextAlign = Paint.Align.Left;
        }

        // A state as a pill: red late, green paid, faint otherwise.
        float Pill(BillStatus status, float right, float baseline)
        {
            paint.TextSize = 11.5f * scale;
            paint.SetTypeface(Typeface.Create(Typeface.SansSerif, TypefaceStyle.Bold));
            var tw = paint.MeasureText(status.StateText);
            var box = new RectF(right - tw - 16 * scale, baseline - 15 * scale, right, baseline + 6 * scale);
            paint.Color = new Color(unchecked((int)StateColor(status, night)));
            canvas.DrawRoundRect(box, 8 * scale, 8 * scale, paint);
            paint.Color = status.IsLate || status.IsPaid ? Color.White : new Color(unchecked((int)main));
            canvas.DrawText(status.StateText, box.Left + 8 * scale, baseline, paint);
            return box.Left;
        }

        if (model.IsSingle)
        {
            var row = model.Rows[0];
            Text("HOÁ ĐƠN", pad, pad + 10 * scale, 11, accent, true, w - 2 * pad);
            Text(row.Name, pad, pad + 34 * scale, 17, main, true, w - 2 * pad);
            Text($"{row.AmountShort} · {row.DueText}", pad, pad + 54 * scale, 12.5f, secondary, false, w - 2 * pad);
            // The state at the bottom, left aligned.
            paint.TextSize = 11.5f * scale;
            var tw = paint.MeasureText(row.Status.StateText) + 16 * scale;
            Pill(row.Status, pad + tw, h - pad - 4 * scale);
            if (row.Status.IsLate)
            {
                paint.SetStyle(Paint.Style.Stroke);
                paint.StrokeWidth = 2.5f * scale;
                paint.Color = new Color(unchecked((int)0xFFE5484Du));
                canvas.DrawRoundRect(1.5f * scale, 1.5f * scale, w - 1.5f * scale, h - 1.5f * scale, 16 * scale, 16 * scale, paint);
                paint.SetStyle(Paint.Style.Fill);
            }
            return bitmap;
        }

        // The month's bills: a title with "Đã trả 2/4", then one row each while there is room.
        Text(model.Title, pad, pad + 12 * scale, 14, main, true, w * 0.6f);
        if (model.Summary.Length > 0) Text(model.Summary, w - pad, pad + 12 * scale, 12, secondary, false, w * 0.4f, Paint.Align.Right);
        var y = pad + 40 * scale;
        var step = 30 * scale;
        var shown = 0;
        foreach (var row in model.Rows)
        {
            if (y + 6 * scale > h - pad) break;
            var left = Pill(row.Status, w - pad, y);
            Text(row.Name, pad, y, 13.5f, row.Status.IsPaid ? secondary : main, !row.Status.IsPaid, left - pad - 8 * scale);
            y += step;
            shown++;
        }
        if (shown < model.Rows.Count && shown > 0)
            Text($"+{model.Rows.Count - shown} hoá đơn nữa", pad, h - pad * 0.6f, 11, secondary, false, w - 2 * pad);
        return bitmap;
    }

    private static string Fit(Paint paint, string text, float room)
    {
        if (room <= 0) return "";
        if (paint.MeasureText(text) <= room) return text;
        for (var n = text.Length - 1; n > 1; n--)
        {
            var cut = text[..n].TrimEnd() + "…";
            if (paint.MeasureText(cut) <= room) return cut;
        }
        return text.Length > 0 ? text[..1] : "";
    }

    /// <summary>A tap opens Wallet on its overview.</summary>
    private static PendingIntent? Open(Context context, int widgetId, BillWidgetModel? model)
    {
        var launch = context.PackageManager?.GetLaunchIntentForPackage(context.PackageName!);
        if (launch is null) return null;
        launch.AddFlags(ActivityFlags.NewTask | ActivityFlags.ClearTop | ActivityFlags.SingleTop);
        launch.PutExtra(ShellIntents.ExtraModule, WalletIds.ModuleId);
        if (model is { IsSingle: true }) launch.PutExtra(ShellIntents.ExtraItem, ItemPrefix + model.Rows[0].Id);
        return PendingIntent.GetActivity(context, 0x6B00 + widgetId, launch, PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable);
    }

    private static (BillWidgetModel? Model, WalletSettings Settings, bool Enabled) Load(int widgetId)
    {
        var settings = new WalletSettings();
        try
        {
            var services = HelmAndroidServices.Current;
            var store = services.GetRequiredService<WalletStore>();
            var capture = services.GetRequiredService<WalletCapture>();
            var book = services.GetRequiredService<BillBook>();
            settings = capture.Settings.Current;
            return (BillWidgetModel.Build(book, settings.WidgetItem(widgetId, ItemPrefix), store.Now, TimeZoneInfo.Local), settings, capture.IsToolEnabled);
        }
        catch (Exception ex)
        {
            WalletNotifications.Log(ex, "Could not load the Bills widget data");
            return (null, settings, true);
        }
    }

    private static (float Width, float Height) SizeOf(AppWidgetManager manager, int widgetId)
    {
        var options = manager.GetAppWidgetOptions(widgetId);
        var width = options?.GetInt(AppWidgetManager.OptionAppwidgetMinWidth) ?? 0;
        var height = options?.GetInt(AppWidgetManager.OptionAppwidgetMaxHeight) ?? 0;
        return (width > 0 ? width : 160, height > 0 ? height : 110);
    }
}

/// <summary>
/// A widget pinned from an overview card has just been placed: the launcher calls back with its id, and the goal or
/// bill it was made from is kept for that widget (<see cref="WalletSettings.WidgetItems"/>).
/// </summary>
[BroadcastReceiver(Exported = false)]
public sealed class WidgetPinnedReceiver : BroadcastReceiver
{
    public const string ExtraItem = "helm.wallet.widget_item";

    public override void OnReceive(Context? context, Intent? intent)
    {
        if (context is null || intent is null) return;
        var id = intent.GetIntExtra(AppWidgetManager.ExtraAppwidgetId, AppWidgetManager.InvalidAppwidgetId);
        var item = intent.GetStringExtra(ExtraItem);
        if (id == AppWidgetManager.InvalidAppwidgetId || string.IsNullOrEmpty(item)) return;
        WidgetItems.Remember(id, item);
        GoalWidgets.RefreshAll(context);
        BillWidgets.RefreshAll(context);
    }
}

/// <summary>What each pinned widget shows, kept in Wallet's settings.</summary>
internal static class WidgetItems
{
    public static void Remember(int widgetId, string item) => Update(s => s.WidgetItems[Key(widgetId)] = item);

    public static void Forget(int[]? widgetIds)
    {
        if (widgetIds is not { Length: > 0 }) return;
        Update(s =>
        {
            foreach (var id in widgetIds) s.WidgetItems.Remove(Key(id));
        });
    }

    private static string Key(int id) => id.ToString(System.Globalization.CultureInfo.InvariantCulture);

    private static void Update(Action<WalletSettings> change)
    {
        try
        {
            HelmAndroidServices.Current.GetRequiredService<WalletCapture>().Settings.Update(change);
        }
        catch (Exception ex)
        {
            WalletNotifications.Log(ex, "Could not keep what a widget shows");
        }
    }
}
