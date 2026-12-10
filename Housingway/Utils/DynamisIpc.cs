using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Plugin;
using Dalamud.Plugin.Ipc;
using Serilog.Core;

namespace Housingway.Utils;

// Heavily yoinked from:
// https://github.com/Ottermandias/OtterGui/blob/main/Services/DynamisIpc.cs
public class DynamisIpc : IDisposable
{
    private readonly IDalamudPluginInterface pluginInterface;

    private readonly ICallGateSubscriber<uint, uint, ulong, Version, object?> initialized;
    private readonly ICallGateSubscriber<object?> disposed;

    private ICallGateSubscriber<nint, string?, object?>? inspectObject;
    private ICallGateSubscriber<nint, uint, string, uint, uint, string?, object?>? inspectRegion;
    private Action<nint, Func<string?>?, string?, ulong, Vector2>? drawPointerAction;
    private ICallGateSubscriber<nint, object?>? imGuiDrawPointerTooltipDetails;
    private ICallGateSubscriber<nint, Func<string?>?, object?>? imGuiOpenPointerContextMenu;
    private ICallGateSubscriber<nint, (string, Type?, uint, uint)>? getClass;
    private ICallGateSubscriber<nint, string?, Type?, (bool, uint)>? isInstanceOf;
    private ICallGateSubscriber<object?>? preloadDataYaml;

    public bool IsSubscribed => VersionMajor > 0;

    public ulong Features { get; private set; }
    public uint VersionMajor { get; private set; }
    public uint VersionMinor { get; private set; }

    public Exception? Error { get; private set; }

    public DynamisIpc(IDalamudPluginInterface pi)
    {
        pluginInterface = pi;

        try
        {
            initialized =
                pluginInterface.GetIpcSubscriber<uint, uint, ulong, Version, object?>("Dynamis.ApiInitialized");
            initialized.Subscribe(OnInitialized);
            disposed = pluginInterface.GetIpcSubscriber<object?>("Dynamis.ApiDisposing");
            disposed.Subscribe(OnDisposed);
            UpdateVersion();
            Error = null;
        }
        catch (Exception ex)
        {
            initialized = null!;
            disposed = null!;
            Error = ex;
            Service.Log.Error($"Error subscribing to Dynamis IPC Events:\n{ex}");
        }
    }


    public void Dispose()
    {
        Error = null;
        VersionMajor = 0;
        OnDisposed();
        initialized.Unsubscribe(OnInitialized);
        disposed.Unsubscribe(OnDisposed);
    }

    public void InspectObject(nint address, string? name = null)
        => inspectObject?.InvokeAction(address, name);

    public void InspectRegion(nint address, uint size, string typeName, uint typeTemplateId, uint classKindId,
        string? name = null)
        => inspectRegion?.InvokeAction(address, size, typeName, typeTemplateId, classKindId, name);

    public void DrawTooltipDetails(nint address)
        => imGuiDrawPointerTooltipDetails?.InvokeAction(address);

    public void OpenContextMenu(nint address, Func<string?>? name = null)
        => imGuiOpenPointerContextMenu?.InvokeAction(address, name);

    public (string Name, Type? BestManagedType, uint EstimatedSize, uint Displacement) GetClass(nint address)
        => getClass?.InvokeFunc(address) ?? ("Unavailable", null, 0, 0);

    public (bool IsInstance, uint Displacement) IsInstanceOf(nint address, string? className, Type? classType)
        => isInstanceOf?.InvokeFunc(address, className, classType) ?? (false, 0);

    public void DrawPointer(nint address, Func<string?>? name = null, string? customText = null, DrawPointerFlags flags = DrawPointerFlags.None, ImGuiSelectableFlags selectableFlags = ImGuiSelectableFlags.None, Vector2 size = default)
    {
        if (drawPointerAction is not null)
        {
            drawPointerAction.Invoke(address, name, customText, unchecked((uint)selectableFlags | ((ulong)flags << 32)), size);
        }
        else
        {
            using (ImRaii.PushFont(UiBuilder.MonoFont, customText is null ? address != nint.Zero : flags.HasFlag(DrawPointerFlags.MonoFont)))
            {
                using var style = ImRaii.PushStyle(ImGuiStyleVar.Alpha, ImGui.GetStyle().Alpha * 0.5f, customText is null ? address == nint.Zero : flags.HasFlag(DrawPointerFlags.Semitransparent));
                style.Push(ImGuiStyleVar.SelectableTextAlign, new Vector2(1.0f, 0.5f), size != default || flags.HasFlag(DrawPointerFlags.RightAligned));
                if (ImGui.Selectable(customText ?? (address == nint.Zero ? "nullptr" : $"0x{address:X}"), flags.HasFlag(DrawPointerFlags.Selected), selectableFlags, size))
                {
                    try
                    {
                        ImGui.SetClipboardText($"0x{address:X}");
                    }
                    catch
                    {
                        // ignored
                    }
                }
            }

            if (ImGui.IsItemHovered())
            {
                ImGui.SetTooltip("Click to copy to clipboard."u8);
            }
        }
    }

    public unsafe void DrawPointer(void* address, Func<string?>? name = null, string? customText = null,
        DrawPointerFlags flags = DrawPointerFlags.None,
        ImGuiSelectableFlags selectableFlags = ImGuiSelectableFlags.None,
        Vector2 size = default)
        => DrawPointer((nint)address, name, customText, flags, selectableFlags, size);

    private void OnInitialized(uint major, uint minor, ulong flags, Version _)
    {
        OnDisposed();
        if (major is not 1)
        {
            Service.Log.Debug($"Could not attach to Dynamis {VersionMajor}.{VersionMinor}, only 1.X is supported.");
            return;
        }

        if (minor < 6)
        {
            Service.Log.Debug($"Could not attach to Dynamis {VersionMajor}.{VersionMinor}, only 1.6 or higher is supported.");
            return;
        }

        VersionMajor = major;
        VersionMinor = minor;
        Features = flags;

        try
        {
            inspectObject = pluginInterface.GetIpcSubscriber<nint, string?, object?>("Dynamis.InspectObject.V2");
            inspectRegion = pluginInterface.GetIpcSubscriber<nint, uint, string, uint, uint, string?, object?>("Dynamis.InspectRegion.V2");
            imGuiDrawPointerTooltipDetails = pluginInterface.GetIpcSubscriber<nint, object?>("Dynamis.ImGuiDrawPointerTooltipDetails.V1");
            imGuiOpenPointerContextMenu = pluginInterface.GetIpcSubscriber<nint, Func<string?>?, object?>("Dynamis.ImGuiOpenPointerContextMenu.V1");
            getClass = pluginInterface.GetIpcSubscriber<nint, (string, Type?, uint, uint)>("Dynamis.GetClass.V1");
            isInstanceOf = pluginInterface.GetIpcSubscriber<nint, string?, Type?, (bool, uint)>("Dynamis.IsInstanceOf.V1");
            preloadDataYaml = pluginInterface.GetIpcSubscriber<object?>("Dynamis.PreloadDataYaml.V1");
            drawPointerAction = pluginInterface.GetIpcSubscriber<Action<nint, Func<string?>?, string?, ulong, Vector2>>("Dynamis.GetImGuiDrawPointerDelegate.V3").InvokeFunc();
            Service.Log.Verbose("Preloading Dynamis data.yml...");
            preloadDataYaml.InvokeAction();
            Service.Log.Debug($"Attached to Dynamis {VersionMajor}.{VersionMinor}.");
        }
        catch (Exception ex)
        {
            Error = ex;
            Service.Log.Error($"Error subscribing to Dynamis IPC:\n{ex}");
            OnDisposed();
        }
    }

    private void OnDisposed()
    {
        if (VersionMajor > 0)
            Service.Log.Debug($"Detaching from Dynamis {VersionMajor}.{VersionMinor}.");
        Error = null;
        VersionMajor = 0;
        VersionMinor = 0;
        Features = 0;

        inspectObject = null;
        inspectRegion = null;
        getClass = null;
        isInstanceOf = null;
        preloadDataYaml = null;
        drawPointerAction = null;
        imGuiDrawPointerTooltipDetails = null;
        imGuiOpenPointerContextMenu = null;
    }

    private void UpdateVersion()
    {
        try
        {
            if (pluginInterface.GetIpcSubscriber<(uint Major, uint Minor, ulong Flags)>("Dynamis.GetApiVersion") is { } subscriber)
            {
                (uint major, uint minor, ulong flags) = subscriber.InvokeFunc();
                OnInitialized(major, minor, flags, null!);
            }
            else
            {
                OnDisposed();
            }
        }
        catch (Exception ex)
        {
            Error = ex;
            Service.Log.Verbose($"Error subscribing to Dynamis IPC:\n{ex}");
            OnDisposed();
        }
    }

    // See https://github.com/Exter-N/Dynamis/blob/main/Dynamis/UI/ImGuiComponents.cs
    [Flags]
    public enum DrawPointerFlags : uint
    {
        None = 0,

        /// <summary>
        /// Draws the ImGui selectable as selected.
        /// </summary>
        Selected = 1,

        /// <summary>
        /// Draws the supplied custom text in a monospace font.
        /// Applied to the default text if the pointer is not null.
        /// </summary>
        MonoFont = 2,

        /// <summary>
        /// Draws the supplied custom text with halved opacity.
        /// Applied to the default text if the pointer is null.
        /// </summary>
        Semitransparent = 4,

        /// <summary>
        /// Aligns the text to the right horizontally and centers it vertically.
        /// Always applied when passed an explicit size.
        /// </summary>
        RightAligned = 8,
    }
}