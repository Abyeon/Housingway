using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Components;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using FFXIVClientStructs.FFXIV.Client.LayoutEngine;
using FFXIVClientStructs.FFXIV.Client.LayoutEngine.Group;
using FFXIVClientStructs.Interop;
using Lumina.Extensions;

namespace Housingway.Tweaks;

public class HighlightPhasedObjectsConfig
{
    public ObjectHighlightColor HighlightColor = ObjectHighlightColor.Green;
    public bool HighlightInLayoutMode = false;
}

public partial class HighlightPhasedObjects
{
    public override unsafe void DrawConfig()
    {
        bool highlightInLayoutMode = Config.HighlightInLayoutMode;
        if (ImGui.Checkbox("Highlight In Layout Mode", ref highlightInLayoutMode))
        {
            Config.HighlightInLayoutMode = highlightInLayoutMode;
            Plugin.Configuration.Save();
        }
        
        ImGuiComponents.HelpMarker("Whether the plugin should track and highlight furniture when you editing your house.");
        
        string[] names = Enum.GetNames<ObjectHighlightColor>();
        int currColor = (int)Config.HighlightColor;

        if (ImGui.Combo("Highlight Color", ref currColor, names, names.Length))
        {
            Config.HighlightColor = (ObjectHighlightColor)currColor;
            Plugin.Configuration.Save();
        }
        
        ImGuiComponents.HelpMarker("Black can sometimes cause a fun graphical glitch that makes seeing phased objects very easy.");

        var layout = LayoutWorld.Instance()->HousingLayoutController;
        var mode = layout->LayoutMode.ToString();
        ImGui.InputText("Mode", ref mode, flags: ImGuiInputTextFlags.ReadOnly);
        var lastMode = layout->PreviousMode.ToString();
        ImGui.InputText("Previous Mode", ref lastMode, flags: ImGuiInputTextFlags.ReadOnly);
        
        var state = layout->FurnitureState.ToString();
        ImGui.InputText("Furniture State", ref state, flags: ImGuiInputTextFlags.ReadOnly);

        Plugin.DynamisIpc.DrawPointer(layout->HoveredInstance);
        Plugin.DynamisIpc.DrawPointer(layout->SelectedInstance);
        
        var saved = layout->SavedTransform;
        ImGui.InputFloat3("Saved Transform", ref saved.Translation, flags: ImGuiInputTextFlags.ReadOnly);
        ImGui.InputFloat3("Saved Scale", ref saved.Scale, flags: ImGuiInputTextFlags.ReadOnly);

        var update = layout->UpdatePending;
        ImGui.Checkbox("Update Pending", ref update);
        
        foreach ((Pointer<SharedGroupLayoutInstance> instance, Pointer<HousingObject> housingObject) in LayoutWorld.Instance()->HousingLayoutController->FurnitureMap)
        {
            Plugin.DynamisIpc.DrawPointer(instance);
            ImGui.SameLine();
            ImGui.Text("Group");

            Plugin.DynamisIpc.DrawPointer(housingObject);
            ImGui.SameLine();
            ImGui.Text("Object");
        }
    }
}
