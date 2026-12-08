using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.ImGuiFileDialog;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using Dalamud.Utility;
using ECommons.DalamudServices;
using ECommons.MathHelpers;
using Lumina.Excel.Sheets;
using ReMakePlacePlugin.Objects;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Reflection;
using static ReMakePlacePlugin.Gui.UiHelpers;
using static ReMakePlacePlugin.ReMakePlacePlugin;

namespace ReMakePlacePlugin.Gui;

public class ConfigurationWindow : Window, IDisposable
{
    private string CustomTag = string.Empty;
    private bool ShowMissingFurnitureOnly;
    private readonly Dictionary<uint, uint> iconToFurniture = new() { };

    private readonly Vector4 PURPLE = new(0.26275f, 0.21569f, 0.56863f, 1f);
    private readonly Vector4 PURPLE_ALPHA = new(0.26275f, 0.21569f, 0.56863f, 0.5f);

    private FileDialogManager FileDialogManager { get; }
    public Configuration Config { get; init; }
    public ReMakePlacePlugin Plugin { get; init; }

    public ConfigurationWindow(ReMakePlacePlugin plugin)
        : base($"ReMakePlace v{Assembly.GetExecutingAssembly().GetName().Version}###ReMakePlacePlugin", ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse)
    {
        Plugin = plugin;
        Config = plugin.Config;
        FileDialogManager = new FileDialogManager()
        {
            AddedWindowFlags = ImGuiWindowFlags.NoCollapse | ImGuiWindowFlags.NoDocking,
        };
    }

    public void Dispose()
    {
        // no-op
    }

    private void SafeMatch()
    {
        if (Memory.Instance.IsHousingMode())
            Plugin.MatchLayout();
    }

    public override void Draw()
    {
        SafeMatch();
        DrawScreen();

        Vector2 leftPanelSize = new Vector2(140 * ImGuiHelpers.GlobalScale, ImGui.GetWindowHeight() - 30 * ImGuiHelpers.GlobalScale);

        using (ImRaii.Child("LeftFloat", leftPanelSize, false, ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse))
        {
            var availX = ImGui.GetContentRegionAvail().X;
            string pluginDir = Svc.PluginInterface.AssemblyLocation.DirectoryName!;
            var imagePath = Path.Combine(pluginDir, "images/icon.png");
            var image = Svc.Texture.GetFromFile(imagePath).GetWrapOrDefault();
            if (image != null)
                ImGui.Image(image.Handle, availX.ToVector2());

            using (ImRaii.Child("MenuAndSettings", ImGui.GetContentRegionAvail()))
            {
                DrawMainMenu();
                DrawGeneralSettings();
            }
        }

        ImGui.SameLine();

        ImGui.BeginChild("RightFloat", border: true);
        ImGui.Text($"현재 파일 위치:"); ImGui.SameLine();
        ImGui.Selectable((Config.SaveLocation.IsNullOrEmpty() ? "선택된 파일 없음" : Config.SaveLocation), false, ImGuiSelectableFlags.Disabled);
        ImGui.Text("누락된 가구, 염색이 일치하지 않는 가구, 선택하지 않은 층의 가구는 회색으로 표시됩니다");
        DrawItemListRegion();
        ImGui.EndChild();
        this.FileDialogManager.Draw();
    }

    public override void PreDraw()
    {
        base.PreDraw();
        ImGui.PushStyleColor(ImGuiCol.TitleBgActive, PURPLE);
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered, PURPLE_ALPHA);
        ImGui.PushStyleColor(ImGuiCol.ButtonActive, PURPLE_ALPHA);
        ImGui.SetNextWindowSize(new Vector2(680, 550), ImGuiCond.FirstUseEver);
    }

    public override void PostDraw()
    {
        base.PostDraw();
        ImGui.PopStyleColor(3);
        ImGui.End();
    }

    #region Basic UI

    private void LogLayoutMode()
    {
        if (Memory.Instance.GetCurrentTerritory() == Memory.HousingArea.Island)
        {
            LogError("(꼬마친구/하우징 관리 → 가구 외형 배치)");
        }
        else
        {
            LogError("(하우징 → 실내/실외 가구)");
        }
    }

    private bool CheckModeForSave()
    {
        if (Memory.Instance.IsHousingMode()) return true;

        LogError("배치 모드가 아닐 때는 배치 정보를 저장할 수 없습니다.");
        LogLayoutMode();
        return false;
    }

    private bool CheckModeForLoad(bool ApplyLayout = false)
    {
        if (!Memory.Instance.IsHousingMode())
        {
            if (ApplyLayout)
                LogError("가구 배치 조정 모드에서만 배치를 불러오고 적용할 수 있습니다.");

            return false;
        }

        if (ApplyLayout)
        {
            if (!Memory.Instance.CanEditItem())
            {
                LogError("가구 배치 조정 모드에서만 배치를 불러오고 적용할 수 있습니다.");
                return false;
            }
        }
        else
        {
            if (!Memory.Instance.CanEditItem() && !Memory.Instance.CanDyeItem())
            {
                LogError("가구 배치 조정 모드 또는 가구 염색 모드에서만 배치를 불러올 수 있습니다.");
                return false;
            }
        }

        return true;
    }

    private bool CheckModeForApplyDyes()
    {
        if (!Memory.Instance.IsHousingMode() || !Memory.Instance.CanDyeItem())
        {
            LogError("가구 염색 모드에서만 염색 정보를 불러와 적용할 수 있습니다.");
            return false;
        }

        return true;
    }

    private void SaveLayoutToFile()
    {
        if (!CheckModeForSave()) return;

        try
        {
            Plugin.GetGameLayout();
            ReMakePlacePlugin.LayoutManager.ExportLayout();
        }
        catch (Exception e)
        {
            LogError($"저장 오류: {e.Message}", e.StackTrace);
        }
    }

    private void LoadLayoutFromFile(bool ApplyLayout = false)
    {
        if (!Config.SaveLocation.IsNullOrEmpty())
        {
            try
            {
                SaveLayoutManager.ImportLayout(Config.SaveLocation);
                Log(String.Format("가구 {0}개를 불러왔습니다.", Plugin.InteriorItemList.Count + Plugin.ExteriorItemList.Count));

                if (CheckModeForLoad(ApplyLayout))
                {
                    Plugin.MatchLayout();
                    Config.ResetRecord();
                    if (ApplyLayout)
                        Plugin.ApplyLayout();
                }
                else
                    Config.ResetRecord();
            }
            catch (Exception e)
            {
                LogError($"불러오기 오류: {e.Message}", e.StackTrace);
            }
        }
    }

    private void ApplyDyesFromFile()
    {
        if (!Config.SaveLocation.IsNullOrEmpty())
        {
            try
            {
                SaveLayoutManager.ImportLayout(Config.SaveLocation);
                Log(String.Format("가구 {0}개를 불러왔습니다.", Plugin.InteriorItemList.Count + Plugin.ExteriorItemList.Count));

                if (CheckModeForApplyDyes())
                {
                    Plugin.MatchLayout();
                    Config.ResetRecord();
                    Plugin.ApplyDyes();
                }
                else
                    Config.ResetRecord();
            }
            catch (Exception e)
            {
                LogError($"염색 적용 오류: {e.Message}", e.StackTrace);
            }
        }
    }

    private void PlaceItemsFromFile()
    {
        if (!Config.SaveLocation.IsNullOrEmpty())
        {
            try
            {
                SaveLayoutManager.ImportLayout(Config.SaveLocation);
                Log(String.Format("가구 {0}개를 불러왔습니다.", Plugin.InteriorItemList.Count + Plugin.ExteriorItemList.Count));

                if (CheckModeForLoad())
                {
                    Plugin.MatchLayout();
                    Config.ResetRecord();
                    Plugin.ApplyLayout(true);
                }
                else
                    Config.ResetRecord();
            }
            catch (Exception e)
            {
                LogError($"가구 배치 오류: {e.Message}", e.StackTrace);
            }
        }
    }

    private void ApplyInteriorOffsetFromFile()
    {
        if (Config.SaveLocation.IsNullOrEmpty())
            return;

        if (Memory.Instance.GetCurrentTerritory() != Memory.HousingArea.Indoors)
        {
            LogError("실내 하우징에서만 실내 가구 일괄 이동을 사용할 수 있습니다.");
            return;
        }

        if (!CheckModeForLoad(true))
            return;

        var offset = new Vector3(Config.InteriorOffsetX, Config.InteriorOffsetY, Config.InteriorOffsetZ);
        if (!float.IsFinite(offset.X) || !float.IsFinite(offset.Y) || !float.IsFinite(offset.Z))
        {
            LogError("이동량에는 유효한 숫자를 입력해야 합니다.");
            return;
        }

        if (offset == Vector3.Zero)
        {
            Log("이동량이 모두 0이므로 실행하지 않았습니다.");
            return;
        }

        if (ReMakePlacePlugin.CurrentlyPlacingItems)
        {
            LogError("이미 가구 배치 작업이 진행 중입니다. 완료된 후 다시 시도해 주세요.");
            return;
        }

        try
        {
            // Re-import every time so repeated use never accumulates offsets in memory or edits the source JSON.
            SaveLayoutManager.ImportLayout(Config.SaveLocation);

            // MatchLayout normally respects the user's floor filters. Temporarily enable every floor
            // so furniture on unselected floors also receives a valid game-object match.
            bool basement = Config.Basement;
            bool groundFloor = Config.GroundFloor;
            bool upperFloor = Config.UpperFloor;
            int moved = 0;
            int unmatched = 0;
            try
            {
                Config.Basement = true;
                Config.GroundFloor = true;
                Config.UpperFloor = true;
                Plugin.MatchLayout();
            }
            finally
            {
                Config.Basement = basement;
                Config.GroundFloor = groundFloor;
                Config.UpperFloor = upperFloor;
            }

            Config.ResetRecord();

            foreach (var item in Plugin.InteriorItemList)
            {
                if (item.ItemStruct == IntPtr.Zero)
                {
                    unmatched++;
                    continue;
                }

                item.X += offset.X;
                item.Y += offset.Y;
                item.Z += offset.Z;
                item.CorrectLocation = false;
                item.CorrectRotation = false;
                moved++;
            }

            if (moved == 0)
            {
                LogError("이동할 수 있는 실내 가구를 찾지 못했습니다. 배치 파일과 현재 실내 가구를 확인해 주세요.");
                return;
            }

            Plugin.ApplyLayout(allInteriorFloors: true);
            Log($"실내 가구 {moved}개에 이동량 ({offset.X:0.##}, {offset.Y:0.##}, {offset.Z:0.##})을 적용합니다." +
                (unmatched > 0 ? $" 매칭되지 않은 가구 {unmatched}개는 건너뜁니다." : string.Empty));
        }
        catch (Exception e)
        {
            LogError($"실내 가구 일괄 이동 오류: {e.Message}", e.StackTrace);
        }
    }

    private void DrawItemListRegion()
    {
        ImGui.BeginChild("ItemListRegion");
        ImGui.PushStyleColor(ImGuiCol.Header, PURPLE_ALPHA);
        ImGui.PushStyleColor(ImGuiCol.HeaderHovered, PURPLE);
        ImGui.PushStyleColor(ImGuiCol.HeaderActive, PURPLE);

        var furnitureSections = new List<(string label, List<HousingItem> items, List<Fixture> fixtures, bool unused)>
            {
                ("실내",Plugin.InteriorItemList, Plugin.Layout.interiorFixture, false),
                ("실외",Plugin.ExteriorItemList, Plugin.Layout.exteriorFixture, false),
                ("미사용", Plugin.UnusedItemList, new List<Fixture>{ }, true)
            };

        foreach (var section in furnitureSections)
        {
            ImGui.PushID(section.label);

            if (ImGui.CollapsingHeader($"{section.label} 가구", ImGuiTreeNodeFlags.DefaultOpen))
            {
                if (section.unused) { DrawItemList(section.items, true); }
                else { DrawItemList(section.items); }
            }

            if (!section.unused)
            {
                if (ImGui.CollapsingHeader($"{section.label} 시설물", ImGuiTreeNodeFlags.DefaultOpen))
                {
                    DrawFixtureList(section.fixtures);
                }
            }
            ImGui.PopID();
        }
        ImGui.PopStyleColor(3);
        ImGui.EndChild();
    }

    unsafe private void DrawGeneralSettings()
    {
        if (ImGui.Checkbox("이전 염료 자동 선택", ref Config.SelectPreviousDye)) Config.Save();
        if (Config.ShowTooltips && ImGui.IsItemHovered())
            ImGui.SetTooltip("가구 염색 메뉴를 열 때 이전에 사용한 염료를 자동으로 선택합니다.\n염색을 진행하려면 직접 확인해야 합니다.");

        if (ImGui.Checkbox("염색 확인 자동 진행", ref Config.AutoConfirmDye)) Config.Save();
        if (Config.ShowTooltips && ImGui.IsItemHovered())
            ImGui.SetTooltip("염색할 때 '예' 버튼을 자동으로 누릅니다.");

        if (ImGui.Checkbox("희귀 염료 사용", ref Config.UseRareStains)) Config.Save();
        if (Config.ShowTooltips && ImGui.IsItemHovered())
            ImGui.SetTooltip("순백색, 제트 블랙 등의 희귀 염료도 사용할 수 있습니다.");

        //ImGui.BeginChild("SettingsPanel", new Vector2(ImGui.GetContentRegionAvail().X, ImGui.GetFrameHeightWithSpacing() * 7));
        if (ImGui.Checkbox("가구 이름 표시", ref Config.DrawScreen)) Config.Save();
        if (Config.ShowTooltips && ImGui.IsItemHovered())
            ImGui.SetTooltip("화면에 가구 이름을 표시합니다.");

        //ImGui.SameLine();ImGui.Dummy(new Vector2(10, 0));ImGui.SameLine();

        if (ImGui.Checkbox("도움말 표시", ref Config.ShowTooltips)) Config.Save();

        bool hasFloors = false;
        try
        {
            hasFloors = Memory.Instance.GetCurrentTerritory() == Memory.HousingArea.Indoors && !Memory.Instance.GetIndoorHouseSize().Equals("Apartment");
        }
        catch (NullReferenceException)
        {
            // Thanks zbee
        }

        DrawMainMenuButton($"Teamcraft 내보내기", () =>
        {
            var allItemsList = new Dictionary<string, int>();
            for (int i = 0; i < Plugin.InteriorItemList.Count(); i++)
            {
                var itemId = Plugin.InteriorItemList[i].ItemKey.ToString();
                if (allItemsList.ContainsKey(itemId))
                {
                    allItemsList[itemId]++;
                }
                else
                {
                    allItemsList.Add(itemId, 1);
                }
            }
            for (int i = 0; i < Plugin.ExteriorItemList.Count(); i++)
            {
                var itemId = Plugin.ExteriorItemList[i].ItemKey.ToString();
                if (allItemsList.ContainsKey(itemId))
                {
                    allItemsList[itemId]++;
                }
                else
                {
                    allItemsList.Add(itemId, 1);
                }
            }
            Utils.TeamcraftExport(allItemsList);
        },
        Config.SaveLocation.IsNullOrEmpty(),
        "가구 목록을 Teamcraft로 가져올 수 있는 링크를 생성합니다.",
        ImGui.GetContentRegionAvail().X);
        if (Config.SaveLocation.IsNullOrEmpty())
        {
            if (Config.ShowTooltips && ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            {
                ImGui.SetTooltip("내보낼 파일이 선택되지 않았습니다.");
            }
        }

        ImGui.Separator();
        ImGui.Text("실내 가구 일괄 이동");
        ImGui.PushItemWidth(100);
        if (ImGui.InputFloat("X##InteriorOffset", ref Config.InteriorOffsetX, 0.1f, 1f, "%.2f")) Config.Save();
        if (ImGui.InputFloat("Y##InteriorOffset", ref Config.InteriorOffsetY, 0.1f, 1f, "%.2f")) Config.Save();
        if (ImGui.InputFloat("Z##InteriorOffset", ref Config.InteriorOffsetZ, 0.1f, 1f, "%.2f")) Config.Save();
        ImGui.PopItemWidth();
        if (Config.ShowTooltips && ImGui.IsItemHovered())
            ImGui.SetTooltip("입력한 좌표만큼 실내의 모든 층 가구를 평행 이동합니다.");
        DrawMainMenuButton("실내 전체 이동 적용", ApplyInteriorOffsetFromFile,
            Config.SaveLocation.IsNullOrEmpty(),
            "선택된 배치 파일을 다시 불러와 실내 모든 층의 가구에 X/Y/Z 이동량을 적용합니다. 원본 파일은 변경하지 않습니다.",
            ImGui.GetContentRegionAvail().X);

        ImGui.Text("배치 간격");

        ImGui.Dummy(new Vector2(5, 0)); ImGui.SameLine();
        ImGui.PushItemWidth(60);
        if (ImGui.InputInt("ms", ref Config.LoadInterval))
        {
            Config.Save();
        }
        ImGui.PopItemWidth();
        if (Config.ShowTooltips && ImGui.IsItemHovered()) ImGui.SetTooltip("배치 정보를 적용할 때 가구를 하나씩 배치하는 간격입니다. 너무 짧게 설정하면(예: 200ms) 일부 가구 배치가 누락될 수 있습니다.");

        ImGui.Dummy(new Vector2(10, 0));

        if (hasFloors)
        {
            ImGui.Text("적용할 층");
            float height = ImGui.GetFrameHeightWithSpacing() * 3 + ImGui.GetStyle().WindowPadding.Y;
            float width = 120;
            ImGui.BeginChild("FloorSelection", new Vector2(width, height), true, ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse);
            //if (ImGui.CollapsingHeader("적용할 층")){
            if (Memory.Instance.HasUpperFloor() && ImGui.Checkbox("2층", ref Config.UpperFloor)) Config.Save();
            if (ImGui.Checkbox("1층", ref Config.GroundFloor)) Config.Save();
            if (ImGui.Checkbox("지하", ref Config.Basement)) Config.Save();
            //}
            ImGui.EndChild();
        }
        //ImGui.EndChild();
    }

    unsafe private void DrawMainMenu()
    {
        Vector2 menuDimensions = ImGui.GetContentRegionAvail();

        DrawMainMenuButton($"파일 열기", () =>
        {
            string saveName = Config.SaveLocation.IsNullOrEmpty()
                ? "save"
                : Path.GetFileNameWithoutExtension(Config.SaveLocation);

            FileDialogManager.OpenFileDialog("배치 파일 선택", ".json", (ok, res) =>
            {
                if (!ok) return;
                Config.SaveLocation = res.FirstOrDefault("");
                Config.Save();
                LoadLayoutFromFile();
            }, 1, Path.GetDirectoryName(Config.SaveLocation));
        },
        false,
        "열 파일을 선택합니다.",
        menuDimensions.X);

        DrawMainMenuButton("배치 적용", () =>
        {
            Config.Save();
            LoadLayoutFromFile(true);
        },
        Config.SaveLocation.IsNullOrEmpty(),
        "현재 파일 위치의 배치 정보를 적용합니다.",
        menuDimensions.X);

        var ctrlKeyPressed = ImGui.GetIO().KeyCtrl;
        var dyeingItems = ReMakePlacePlugin.CurrentlyDyeingItems;

        DrawMainMenuButton(dyeingItems ? "염색 중지" : "염색 적용", () =>
        {
            if (dyeingItems)
            {
                Plugin.StopDyeingItems();
            }
            else
            {
                Config.Save();
                ApplyDyesFromFile();
            }
        },
        dyeingItems ? false : (Config.SaveLocation.IsNullOrEmpty() || !ctrlKeyPressed),
        dyeingItems ? "가구 염색 작업을 중지합니다." :
            (ctrlKeyPressed ? "염색을 적용합니다. 가구 염색 창이 열려 있어야 합니다." : "염색을 적용하려면 Ctrl 키를 누르세요."),
        menuDimensions.X);

        //DrawMainMenuButton("Place Items Down", () =>
        //{
        //    Config.Save();
        //    Log($"Number of Items interior {Plugin.InteriorItemList.Count}");
        //    //ReMakePlacePlugin.PlaceItemInternal();
        //    //PlaceItemsFromFile();
        //},
        //Config.SaveLocation.IsNullOrEmpty(),
        //"Tries to place items from Inventory & Storage",
        //menuDimensions.X);

        DrawMainMenuButton("다른 이름으로 저장", () =>
        {
            if (CheckModeForSave())
            {
                string saveName = Config.SaveLocation.IsNullOrEmpty()
                    ? "save"
                    : Path.GetFileNameWithoutExtension(Config.SaveLocation);

                FileDialogManager.SaveFileDialog("저장 위치 선택", ".json", saveName, "json", (ok, res) =>
                {
                    if (!ok) return;
                    Config.SaveLocation = res;
                    Config.Save();
                    SaveLayoutToFile();
                }, Path.GetDirectoryName(Config.SaveLocation));
            }
        },
        false,
        "배치 정보를 새 파일로 저장합니다.",
        menuDimensions.X);

        DrawMainMenuButton("저장",
            SaveLayoutToFile,
            Config.SaveLocation.IsNullOrEmpty(),
            "현재 파일 위치에 배치 정보를 저장합니다.",
            menuDimensions.X);
    }

    private void DrawMainMenuButton(string label, System.Action onClick, bool disabled = false, string? tooltip = null, float width = 100)
    {
        float height = ImGui.GetFrameHeight();

        ImGui.BeginDisabled(disabled);
        if (ImGui.Button(label, new Vector2(width, height)) && !disabled)
            onClick();
        ImGui.EndDisabled();

        if (!string.IsNullOrEmpty(tooltip) && ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            ImGui.SetTooltip(tooltip);
    }


    private void DrawRow(int i, HousingItem housingItem, bool showSetPosition = true, int childIndex = -1)
    {
        ImGui.TableNextColumn();
        if (showSetPosition)
        {
            string uniqueID = childIndex == -1 ? i.ToString() : i.ToString() + "_" + childIndex.ToString();
            bool noMatch = housingItem.ItemStruct == IntPtr.Zero;

            if (!noMatch)
            {
                ImGui.PushStyleVar(ImGuiStyleVar.CellPadding, new Vector2(0.0f, 0.0f));
                ImGui.PushStyleVar(ImGuiStyleVar.SelectableTextAlign, new Vector2(0.5f, 0.5f));
                if (ImGui.Button("설정" + "##" + uniqueID))
                {
                    Plugin.MatchLayout();

                    if (housingItem.ItemStruct != IntPtr.Zero)
                    {
                        SetItemPosition(housingItem);
                    }
                    else
                    {
                        LogError($"{housingItem.Name}의 위치를 설정할 수 없습니다.");
                    }
                }
                ImGui.PopStyleVar(2);
            }
            ImGui.TableNextColumn();
        }

        var displayName = housingItem.Name;

        if (Svc.Data.GetExcelSheet<Item>().TryGetRow(housingItem.ItemKey, out var item))
        {
            DrawIcon(item.Icon, new Vector2(20, 20));
            ImGui.SameLine();
        }

        if (housingItem.ItemStruct == IntPtr.Zero)
        {
            ImGui.PushStyleColor(ImGuiCol.Text, new Vector4(0.5f, 0.5f, 0.5f, 1));
        }
        ImGui.Text(displayName);
        if (ImGui.IsItemClicked()) ImGui.SetClipboardText(displayName);
        ImGui.TableNextColumn();

        if (!housingItem.CorrectLocation) ImGui.PushStyleColor(ImGuiCol.Text, new Vector4(0.5f, 0.5f, 0.5f, 1));
        string posText = $"{housingItem.X:0.0###}, {housingItem.Y:0.0###}, {housingItem.Z:0.0###}";
        float posX = (ImGui.GetCursorPosX() + ImGui.GetColumnWidth() - ImGui.CalcTextSize(posText).X - ImGui.GetScrollX());
        if (posX > ImGui.GetCursorPosX())
            ImGui.SetCursorPosX(posX);
        ImGui.Text(posText);
        if (!housingItem.CorrectLocation) ImGui.PopStyleColor();
        ImGui.TableNextColumn();

        if (!housingItem.CorrectRotation) ImGui.PushStyleColor(ImGuiCol.Text, new Vector4(0.5f, 0.5f, 0.5f, 1));
        string rotateText = $"{Utils.radToDeg(housingItem.Rotate):0.00##}";
        posX = (ImGui.GetCursorPosX() + ImGui.GetColumnWidth() - ImGui.CalcTextSize(rotateText).X - ImGui.GetScrollX());
        if (posX > ImGui.GetCursorPosX())
            ImGui.SetCursorPosX(posX);
        ImGui.Text(rotateText);
        if (!housingItem.CorrectRotation) ImGui.PopStyleColor();
        ImGui.TableNextColumn();

        var stain = Svc.Data.GetExcelSheet<Stain>().GetRowOrDefault(housingItem.Stain);
        var colorName = stain?.Name;

        if (housingItem.Stain != 0)
        {
            Utils.StainButton("dye_" + i, stain.Value, new Vector2(20));
            ImGui.SameLine();

            if (!housingItem.DyeMatch) ImGui.PushStyleColor(ImGuiCol.Text, new Vector4(0.5f, 0.5f, 0.5f, 1));
            ImGui.Text($"{colorName}");
            if (!housingItem.DyeMatch) ImGui.PopStyleColor();
        }
        else if (housingItem.MaterialItemKey != 0)
        {
            if (Svc.Data.GetExcelSheet<Item>().TryGetRow(housingItem.MaterialItemKey, out var mitem))
            {
                if (!housingItem.DyeMatch) ImGui.PushStyleColor(ImGuiCol.Text, new Vector4(0.5f, 0.5f, 0.5f, 1));
                DrawIcon(mitem.Icon, new Vector2(20, 20));
                ImGui.SameLine();
                ImGui.Text(mitem.Name.ToString());
                if (!housingItem.DyeMatch) ImGui.PopStyleColor();
            }
        }
    }

    private void DrawFixtureList(List<Fixture> fixtureList)
    {
        try
        {
            if (ImGui.Button("비우기"))
            {
                fixtureList.Clear();
                Config.Save();
            }

            if (ImGui.BeginTable("FixtureList", 3, ImGuiTableFlags.Borders | ImGuiTableFlags.RowBg | ImGuiTableFlags.Resizable))
            {
                ImGui.TableSetupColumn("층", ImGuiTableColumnFlags.None, 2);
                ImGui.TableSetupColumn("시설물", ImGuiTableColumnFlags.None, 1);
                ImGui.TableSetupColumn("가구", ImGuiTableColumnFlags.None, 5);
                ImGui.TableHeadersRow();

                foreach (var fixture in fixtureList)
                {
                    ImGui.TableNextRow();
                    ImGui.TableNextColumn();
                    ImGui.Text(fixture.level);

                    ImGui.TableNextColumn();
                    ImGui.Text(fixture.type);

                    ImGui.TableNextColumn();
                    if (Svc.Data.GetExcelSheet<Item>().TryGetRow(fixture.itemId, out var item))
                    {
                        DrawIcon(item.Icon, new Vector2(20, 20));
                        ImGui.SameLine();
                    }
                    ImGui.Text(fixture.name);
                }

                ImGui.EndTable();
            }
        }
        catch (Exception e)
        {
            LogError(e.Message, e.StackTrace);
        }

    }

    private void DrawItemList(List<HousingItem> itemList, bool isUnused = false)
    {
        if (!isUnused)
        {
            bool canCheckInstalled = Memory.Instance.IsHousingMode();
            ImGui.BeginDisabled(!canCheckInstalled);
            ImGui.Checkbox("미설치 가구만 표시", ref ShowMissingFurnitureOnly);
            ImGui.EndDisabled();
            if (!canCheckInstalled && ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
                ImGui.SetTooltip("현재 하우징 배치 모드에서만 설치 여부를 확인할 수 있습니다.");

            var currentTerritory = Memory.Instance.GetCurrentTerritory();
            bool isCurrentTerritoryList = currentTerritory == Memory.HousingArea.Indoors
                ? ReferenceEquals(itemList, Plugin.InteriorItemList)
                : ReferenceEquals(itemList, Plugin.ExteriorItemList);
            if (canCheckInstalled && isCurrentTerritoryList)
            {
                ImGui.SameLine();
                var missingItems = itemList.Where(item => item.ItemStruct == IntPtr.Zero).ToList();
                ImGui.BeginDisabled(missingItems.Count == 0);
                if (ImGui.Button("미설치 목록 복사"))
                {
                    ImGui.SetClipboardText(string.Join(Environment.NewLine, missingItems.Select(item => item.Name)));
                    Log($"미설치 가구 {missingItems.Count}개를 클립보드에 복사했습니다.");
                }
                ImGui.EndDisabled();
                if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
                    ImGui.SetTooltip("현재 실내/실외 영역에서 아직 설치되지 않은 가구 이름을 줄바꿈으로 구분해 복사합니다.");
            }
        }

        if (ImGui.Button("정렬"))
        {
            itemList.Sort((x, y) =>
            {
                if (x.Name.CompareTo(y.Name) != 0)
                    return x.Name.CompareTo(y.Name);
                if (x.X.CompareTo(y.X) != 0)
                    return x.X.CompareTo(y.X);
                if (x.Y.CompareTo(y.Y) != 0)
                    return x.Y.CompareTo(y.Y);
                if (x.Z.CompareTo(y.Z) != 0)
                    return x.Z.CompareTo(y.Z);
                if (x.Rotate.CompareTo(y.Rotate) != 0)
                    return x.Rotate.CompareTo(y.Rotate);
                return 0;
            });
            Config.Save();
        }
        ImGui.SameLine();
        if (ImGui.Button("비우기"))
        {
            itemList.Clear();
            Config.Save();
        }
        ImGui.SameLine();
        if (IconTextButton(FontAwesomeIcon.SyncAlt, "새로고침"))
        {
            LoadLayoutFromFile();
        }

        // name, position, r, color, set
        int columns = isUnused ? 4 : 5;


        if (ImGui.BeginTable("ItemList", columns, ImGuiTableFlags.Borders | ImGuiTableFlags.RowBg | ImGuiTableFlags.Resizable | ImGuiTableFlags.SizingStretchProp | ImGuiTableFlags.Reorderable))
        {
            if (!isUnused)
            {
                ImGui.TableSetupColumn("설정", ImGuiTableColumnFlags.WidthFixed | ImGuiTableColumnFlags.NoResize, 25f * ImGuiHelpers.GlobalScale); // Making this fixed with can render it truncated and unreadable on higher scalings
            }

            // Stretch columns with relative weights
            ImGui.TableSetupColumn("가구", ImGuiTableColumnFlags.WidthStretch, 1.8f);           // Wider
            ImGui.TableSetupColumn("위치 (X,Y,Z)", ImGuiTableColumnFlags.WidthStretch, 1.5f);
            ImGui.TableSetupColumn("회전", ImGuiTableColumnFlags.WidthStretch, 0.5f);
            ImGui.TableSetupColumn("염료/재질", ImGuiTableColumnFlags.WidthStretch, 1.0f);

            ImGui.TableHeadersRow();

            // Only compare installed items in the currently active housing area.
            var currentTerritory = Memory.Instance.GetCurrentTerritory();
            bool isCurrentTerritoryList = currentTerritory == Memory.HousingArea.Indoors
                ? ReferenceEquals(itemList, Plugin.InteriorItemList)
                : ReferenceEquals(itemList, Plugin.ExteriorItemList);
            bool filterMissing = ShowMissingFurnitureOnly && Memory.Instance.IsHousingMode() && !isUnused && isCurrentTerritoryList;
            var displayItems = itemList
                .Select((item, index) => new { Item = item, Index = index })
                .Where(entry => !filterMissing || entry.Item.ItemStruct == IntPtr.Zero)
                .ToList();

            for (int i = 0; i < displayItems.Count; i++)
            {
                var housingItem = displayItems[i].Item;

                ImGui.TableNextRow();
                DrawRow(displayItems[i].Index, housingItem, !isUnused);
                if (housingItem.ItemStruct == IntPtr.Zero)
                {
                    ImGui.PopStyleColor();
                }
            }

            ImGui.EndTable();
        }
    }

    #endregion

    #region Draw Screen

    protected void DrawScreen()
    {
        if (Config.DrawScreen)
            DrawItemOnScreen();
    }

    private unsafe void DrawItemOnScreen()
    {

        if (Memory.Instance == null) return;

        var itemList = Memory.Instance.GetCurrentTerritory() == Memory.HousingArea.Indoors ? Plugin.InteriorItemList : Plugin.ExteriorItemList;

        for (int i = 0; i < itemList.Count(); i++)
        {
            var player = Svc.Objects.LocalPlayer;
            if (player == null) return;
            var playerPos = player.Position;
            var housingItem = itemList[i];

            if (housingItem.ItemStruct == IntPtr.Zero) continue;

            var itemStruct = (HousingItemStruct*)housingItem.ItemStruct;

            var itemPos = new Vector3(itemStruct->Position.X, itemStruct->Position.Y, itemStruct->Position.Z);
            if (Config.HiddenScreenItemHistory.IndexOf(i) >= 0) continue;
            if (Config.DrawDistance > 0 && (playerPos - itemPos).Length() > Config.DrawDistance)
                continue;
            var displayName = housingItem.Name;
            if (Svc.GameGui.WorldToScreen(itemPos, out var screenCoords))
            {
                ImGui.PushID("HousingItemWindow" + i);
                ImGui.SetNextWindowPos(new Vector2(screenCoords.X, screenCoords.Y));
                ImGui.SetNextWindowBgAlpha(0.8f);
                if (ImGui.Begin("HousingItem" + i,
                    ImGuiWindowFlags.NoDecoration |
                    ImGuiWindowFlags.AlwaysAutoResize |
                    ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoMove |
                    ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoNav))
                {

                    ImGui.Text(displayName);

                    ImGui.SameLine();

                    if (ImGui.Button("설정" + "##ScreenItem" + i.ToString()))
                    {
                        if (!Memory.Instance.CanEditItem())
                        {
                            LogError("가구 배치 조정 모드가 아닐 때는 위치를 설정할 수 없습니다.");
                            continue;
                        }

                        SetItemPosition(housingItem);
                        Config.HiddenScreenItemHistory.Add(i);
                        Config.Save();
                    }

                    ImGui.SameLine();
                    ImGui.End();
                }

                ImGui.PopID();
            }
        }
    }

    #endregion
}