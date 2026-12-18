using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Colors;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Utility;
using Dalamud.Utility.Numerics;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using FFXIVClientStructs.FFXIV.Client.Graphics;
using FFXIVClientStructs.FFXIV.Client.LayoutEngine;
using FFXIVClientStructs.FFXIV.Client.LayoutEngine.Layer;
using FFXIVClientStructs.FFXIV.Common.Component.BGCollision;
using FFXIVClientStructs.FFXIV.Common.Component.BGCollision.Math;
using Housingway.Render;
using Housingway.Utils;
using Housingway.Utils.Extensions;
using Pictomancy;
using ColliderType = FFXIVClientStructs.FFXIV.Common.Component.BGCollision.ColliderType;
using Stains = Lumina.Excel.Sheets.Stain;

namespace Housingway.Tweaks;

public enum DebugView
{
    None = 0,
    Collision = 1,
    PhaseRange = 2,
    SnapRange = 3
}

public class FurnitureInfoConfig
{
    public DebugView DebugView { get; set; } = DebugView.Collision;
}

public partial class FurnitureInfo
{
    private Furniture? selectedFurniture;
    private const int InfoHeight = 200;

    private string search = string.Empty;
    
    private IEnumerable<Furniture> FilteredFurniture => HousingService.CurrentFurniture.Values.Where(x =>
    {
        unsafe
        {
            var obj = x.Object;
            return !obj.IsNull && obj.Value->NameString.Contains(search, StringComparison.InvariantCultureIgnoreCase);
        }
    });

    public override void DrawConfig()
    {
        float height = ImGui.GetContentRegionAvail().Y;

        if (selectedFurniture.HasValue && !HousingService.CurrentFurniture.ContainsKey(selectedFurniture.Value.Id))
        {
            selectedFurniture = null;
        }
        
        if (selectedFurniture is { IsValid: true })
        {
            height -= InfoHeight * ImGuiHelpers.GlobalScale;
        }
        
        Search();
        
        using (var child = ImRaii.Child($"Furniture List", new Vector2(ImGui.GetContentRegionAvail().X, height)))
        {
            if (!child.Success) return;
            DrawList();
        }

        if (selectedFurniture is not { IsValid: true }) return;

        using var _ = ImRaii.PushStyle(ImGuiStyleVar.WindowPadding, new Vector2(5f, 5f));
        using var color = ImRaii.PushColor(ImGuiCol.ChildBg, ImGuiColors.DalamudWhite with { W = 0.05f });
        using var rounding = ImRaii.PushStyle(ImGuiStyleVar.ChildRounding, 5f);
        using (var infoChild = ImRaii.Child($"Furniture Info", ImGui.GetContentRegionAvail(), false, ImGuiWindowFlags.AlwaysUseWindowPadding))
        {
            if (!infoChild.Success) return;
            DrawSelected();
        }
    }
    
    private void Search()
    {
        using var frame = ImRaii.PushStyle(ImGuiStyleVar.FramePadding, new Vector2(5f, 6f) * ImGuiHelpers.GlobalScale);
        using var round = ImRaii.PushStyle(ImGuiStyleVar.FrameRounding, 5f);
        using var width = ImRaii.ItemWidth(ImGui.GetContentRegionAvail().X);

        ImGui.InputTextWithHint("###SearchBar", "Search for furniture...", ref search);
    }

    private unsafe void DrawList()
    {
        if (Service.ObjectTable.LocalPlayer == null) return;
        var playerPos = Service.ObjectTable.LocalPlayer.Position;
        
        int id = 0;
        foreach (var furn in FilteredFurniture)
        {
            if (!furn.IsValid) continue;

            using var _ = ImRaii.PushId(id++);
            var obj = furn.Object;

            float dist = Vector3.Distance(playerPos, obj.Value->Position);

            bool selected = selectedFurniture.HasValue && selectedFurniture.Value.Id == furn.Id;
            if (ImGui.Selectable($"[{dist:F}] {obj.Value->NameString}", selected))
            {
                if (selectedFurniture is { IsValid: true })
                    obj.Value->Highlight(ObjectHighlightColor.None);
                
                selectedFurniture = furn;
                obj.Value->Highlight(ObjectHighlightColor.Magenta);
            }

            bool hovered = ImGui.IsItemHovered();
            if (hovered)
            {
                DrawLineToGamePos(obj.Value->Position, 0xFF00FF00);
            }

            if (selectedFurniture != null && selectedFurniture.Equals(furn)) continue;
            if (hovered)
            {
                obj.Value->Highlight(ObjectHighlightColor.Green);
            }
            else
            {
                obj.Value->Highlight(ObjectHighlightColor.None);
            }
        }
    }

    private unsafe void DrawSelected()
    {
        if (selectedFurniture is not { IsValid: true })
        {
            ImGui.Text("No furniture selected!");
            return;
        }

        Furniture furn = selectedFurniture.Value;
        var obj = furn.Object;
        var group = furn.Group;
        var collider = furn.Collider;
        
        if (ImGui.Button("Open In EXDViewer", new Vector2(ImGui.GetContentRegionAvail().X, 0)))
        {
            switch (furn.Row.FurnitureType)
            {
                case HousingObjectType.YardObject:
                    Util.OpenLink($"https://exd.camora.dev/sheet/HousingYardObject#R{furn.Row.RowId}");
                    break;
                case HousingObjectType.Furniture:
                    Util.OpenLink($"https://exd.camora.dev/sheet/HousingFurniture#R{furn.Row.RowId}");
                    break;
                default:
                    throw new ArgumentOutOfRangeException();
            }
        }
        
        string? name = obj.Value->NameString;
        ImGui.InputText("Name", ref name, flags: ImGuiInputTextFlags.ReadOnly);

        if (group.Value->ResourceHandle != null)
        {
            string path = group.Value->ResourceHandle->FileName.ToString();
            ImGui.InputText("Path", ref path, flags: ImGuiInputTextFlags.ReadOnly);
        }

        if (group.Value->StainInfo != null)
        {
            var flags = (SharedGroupStainFlagsEx)group.Value->StainInfo->Flags;
            string value = flags.ToString();
            ImGui.InputText("StainInfo Flags", ref value, flags: ImGuiInputTextFlags.ReadOnly);
        }

        if (collider != null)
        {
            string collType = collider.Value->GetColliderType().ToString();
            ImGui.InputText("Collision Type", ref collType, flags: ImGuiInputTextFlags.ReadOnly);
            
            string mask = collider.GetMaterialMask().ToString();
            ImGui.InputText("Material Mask", ref mask, flags: ImGuiInputTextFlags.ReadOnly);

            string value = collider.GetMaterialFlag().ToString();
            ImGui.InputText("Material Value", ref value, flags: ImGuiInputTextFlags.ReadOnly);

            var types = collider.GetMaterialTypes();
            string type = string.Join(", ", types);
            ImGui.InputText("Material Type", ref type, flags: ImGuiInputTextFlags.ReadOnly);

            #if DEBUG
            string[] materials = Enum.GetNames<MaterialType>();
            int currType = (int)types.FirstOrDefault();
            
            if (ImGui.Combo("Set Type", ref currType, materials, materials.Length))
            {
                collider.SetMaterialType((MaterialType)currType);
            }
            #endif
        }

        string furnitureType = obj.Value->HousingObjectId.Type.ToString();
        ImGui.InputText("Object Type", ref furnitureType, flags: ImGuiInputTextFlags.ReadOnly);
            
        Vector3 pos = obj.Value->Position;
        ImGui.InputFloat3($"Position", ref pos);
        
        var boundSphere = new Vector4();
        group.Value->GetBoundingSphereImpl(&boundSphere);
        
        var stain = group.Value->StainInfo;
        if (stain != null)
        {
            // byte chosenIndex = stain->ChosenStainIndex;
            byte chosenIndex = obj.Value->ChosenStainIndex;
            byte defaultIndex = stain->DefaultStainIndex;

            var stains = Service.DataManager.GetExcelSheet<Stains>();
            if (stains.TryGetRow(chosenIndex, out var chosenStain))
            {
                var chosenColor = UintToVector4(chosenStain.Color);
                ImGui.ColorEdit4($"Chosen Stain [{chosenStain.Name.ToString()}]", ref chosenColor, ImGuiColorEditFlags.NoInputs);
            }

            if (stains.TryGetRow(defaultIndex, out var defaultStain))
            {
                var defaultColor = UintToVector4(defaultStain.Color);
                ImGui.ColorEdit4($"Default Stain [{defaultStain.Name.ToString()}]", ref defaultColor, ImGuiColorEditFlags.NoInputs);
            }
        }
        
        string[] names = Enum.GetNames<DebugView>();
        int curr = (int)Config.DebugView;
        
        if (ImGui.Combo("Debug Drawing", ref curr, names, names.Length))
        {
            Config.DebugView = (DebugView)curr;
            Plugin.Configuration.Save();
        }

        switch (Config.DebugView)
        {
            case DebugView.Collision:
                if (collider != null && collider.Value->GetColliderType() == ColliderType.Mesh)
                    DrawCollision((ColliderMesh*)collider.Value);
                break;
            case DebugView.PhaseRange: 
                DrawBoundingSphere(boundSphere);
                break;
            case DebugView.SnapRange:
                DrawSnapRange(pos, furn);
                break;
        }
        
        Plugin.DynamisIpc.DrawPointer(obj.Value);
        ImGui.SameLine();
        ImGui.Text("Object");
        
        Plugin.DynamisIpc.DrawPointer(furn.HousingFurniture.Value);
        ImGui.SameLine();
        ImGui.Text("Furniture");

        using (var header = ImRaii.Header("Instances", ImGuiTreeNodeFlags.Framed))
        {
            if (header.Success)
            {
                foreach (var child in group.Value->Instances.Instances)
                {
                    if (child.IsNull) continue;

                    var instance = child.Value->Instance;
                    if (instance == null) continue;

                    using (var _ = ImRaii.Group())
                    {
                        Plugin.DynamisIpc.DrawPointer(child.Value->Instance);

                        ImGui.SameLine();
                        var type = instance->Id.Type;
                        ImGui.Text(type.ToString());

                        if (instance->Id.Type == InstanceType.BgPart)
                        {
                            var graphics = ((BgPartsLayoutInstance*)instance)->GraphicsObject;
                            if (ImGui.SliderByte("Lightness", ref graphics->EmissiveIntensity, 0, 255))
                            {
                                graphics->UpdateRender();
                            }

                            var color = ColorHelpers.RgbaUintToVector4(graphics->Color.RGBA);
                            if (ImGui.ColorEdit4($"Emission Color", ref color, ImGuiColorEditFlags.NoInputs))
                            {
                                graphics->Color = new ByteColor
                                {
                                    A = (byte)(color.W * 255), R = (byte)(color.X * 255), G = (byte)(color.Y * 255),
                                    B = (byte)(color.Z * 255)
                                };
                                graphics->UpdateRender();
                            }
                        }
                    }

                    if (ImGui.IsItemHovered())
                    {
                        var transform = *instance->GetTransformImpl();
                        DrawLineToGamePos(transform.Translation, 0x00FFFFFF);
                    }
                }
            }
        }
    }

    private static Vector4 UintToVector4(uint color)
    {
        return new Vector4(
            ((color >> 16) & 0xFF) / 255.0f,        // Red
            ((color >> 8)  & 0xFF) / 255.0f,        // Green
            (color         & 0xFF) / 255.0f,        // Blue
            ((color >> 24) & 0xFF) / 255.0f      // Alpha
        );
    }
    
    private static void DrawSnapRange(Vector3 pos, Furniture furn)
    {
        using var drawList = PctService.Draw(ImGui.GetBackgroundDrawList(), new PctDrawHints
        {
            UIMask = UIMask.BackbufferAlpha,
            DrawWhenFaded = true,
            DrawInCutscene = true,
            DefaultParams = new PctDxParams
            {
                OccludedAlpha = 0,
                OcclusionTolerance = 0,
                FresnelOpacity = 1f,
                FresnelIntensity = 1f,
                FresnelSpread = 0.1f,
                ProjectionHeight = 0.1f,
                FadeStart = 0f,
            }
        });

        if (drawList is null) return;
        
        float radius = furn.GetSnapDistance();
        drawList.AddSphere(pos, radius, 0x0C5CFF5C);
    }

    private static unsafe void DrawCollision(ColliderMesh* coll)
    {
        using var drawList = PctService.Draw(ImGui.GetBackgroundDrawList(), new PctDrawHints
        {
            UIMask = UIMask.BackbufferAlpha,
            DrawWhenFaded = true,
            DrawInCutscene = true,
            DefaultParams = new PctDxParams
            {
                OccludedAlpha = 0f,
                OcclusionTolerance = 0.05f,
            }
        });
        
        if (drawList is null) return;
        
        if (coll != null && !coll->MeshIsSimple && coll->Mesh != null)
        {
            var mesh = (MeshPCB*)coll->Mesh;
            var node = mesh->RootNode;
            DrawNode(node, ref coll->World);
        }

        return;

        void DrawNode(MeshPCB.FileNode* node, ref Matrix4x3 world)
        {
            while (true)
            {
                if (node == null) return;

                if (node->NumPrims > 0)
                {
                    using var render = new SimpleRender(drawList);
                    render.AddInstance(world);

                    for (int i = 0; i < node->NumVertsRaw + node->NumVertsCompressed; ++i)
                        render.AddVertex(node->Vertex(i));

                    foreach (ref var prim in node->Primitives)
                    {
                        render.AddTriangle(prim.V1, prim.V2, prim.V3);
                    }
                }

                DrawNode(node->Child1, ref world);
                node = node->Child2;
            }
        }
    }

    private static void DrawBoundingSphere(Vector4 boundSphere)
    {
        if (Service.ObjectTable.LocalPlayer == null) return;
        
        using var drawList = PctService.Draw(ImGui.GetBackgroundDrawList(), new PctDrawHints
        {
            UIMask = UIMask.BackbufferAlpha,
            DrawWhenFaded = true,
            DrawInCutscene = true,
            DefaultParams = new PctDxParams
            {
                OccludedAlpha = 0,
                OcclusionTolerance = 0,
                FresnelOpacity = 1f,
                FresnelIntensity = 1f,
                ProjectionHeight = 0.01f
            }
        });
        
        if (drawList is null) return;
        
        var pos = new Vector3(boundSphere.X, boundSphere.Y, boundSphere.Z);
        float radius = boundSphere.W + Service.ObjectTable.LocalPlayer.HitboxRadius;

        Vector4 fillColor = new(0.4f, 0.1f, 1f, 0.35f);
        drawList.AddSphere(pos, radius, ImGui.ColorConvertFloat4ToU32(fillColor));
    }

    private void DrawLineToGamePos(Vector3 pos, uint color)
    {
        if (Service.GameGui.WorldToScreen(pos, out var screenPos))
        {
            var draw = ImGui.GetForegroundDrawList();
            draw.AddLine(ImGui.GetMousePos(), screenPos, color);
            draw.AddCircleFilled(screenPos, 3f, color);
        }
    }
}
