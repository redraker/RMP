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

            using (ImRaii.Child("MenuAnd설정tings", ImGui.GetContentRegionAvail()))
            {
                DrawMainMenu();
                DrawGeneral설정tings();
            }
        }

        ImGui.SameLine();

        ImGui.BeginChild("RightFloat", border: true);
        ImGui.Text($"현재 파일 위치:"); ImGui.SameLine();
        ImGui.Selectable((Config.저장Location.IsNullOrEmpty() ? "선택된 파일 없음" : Config.저장Location), false, ImGuiSelectableFlags.Disabled);
        ImGui.Text("누락된 가구, 염색이 일치하지 않는 가구, 선택하지 않은 층의 가구는 회색으로 표시됩니다");
        Draw가구ListRegion();
        ImGui.EndChild();
        this.FileDialogManager.Draw();
    }

    public override void PreDraw()
    {
        base.PreDraw();
        ImGui.PushStyleColor(ImGuiCol.TitleBgActive, PURPLE);
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered, PURPLE_ALPHA);
        ImGui.PushStyleColor(ImGuiCol.ButtonActive, PURPLE_ALPHA);
        ImGui.설정NextWindowSize(new Vector2(680, 550), ImGuiCond.FirstUseEver);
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

    private bool CheckModeFor저장()
    {
        if (Memory.Instance.IsHousingMode()) return true;

        LogError("배치 모드가 아닐 때는 배치 정보를 저장할 수 없습니다.");
        LogLayoutMode();
        return false;
    }

    private bool CheckModeForLoad(bool 배치 적용Layout = false)
    {
        if (!Memory.Instance.IsHousingMode())
        {
            if (배치 적용Layout)
                LogError("가구 배치 조정 모드에서만 배치를 불러오고 적용할 수 있습니다.");

            return false;
        }

        if (배치 적용Layout)
        {
            if (!Memory.Instance.CanEdit가구())
            {
                LogError("가구 배치 조정 모드에서만 배치를 불러오고 적용할 수 있습니다.");
                return false;
            }
        }
        else
        {
            if (!Memory.Instance.CanEdit가구() && !Memory.Instance.CanDye가구())
            {
                LogError("가구 배치 조정 모드 또는 가구 염색 모드에서만 배치를 불러올 수 있습니다.");
                return false;
            }
        }

        return true;
    }

    private bool CheckModeFor배치 적용Dyes()
    {
        if (!Memory.Instance.IsHousingMode() || !Memory.Instance.CanDye가구())
        {
            LogError("가구 염색 모드에서만 염색 정보를 불러와 적용할 수 있습니다.");
            return false;
        }

        return true;
    }

    private void 저장LayoutToFile()
    {
        if (!CheckModeFor저장()) return;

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

    private void LoadLayoutFromFile(bool 배치 적용Layout = false)
    {
        if (!Config.저장Location.IsNullOrEmpty())
        {
            try
            {
                저장LayoutManager.ImportLayout(Config.저장Location);
                Log(String.Format("가구 {0}개를 불러왔습니다.", Plugin.실내가구List.Count + Plugin.실외가구List.Count));

                if (CheckModeForLoad(배치 적용Layout))
                {
                    Plugin.MatchLayout();
                    Config.ResetRecord();
                    if (배치 적용Layout)
                        Plugin.배치 적용Layout();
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

    private void 배치 적용DyesFromFile()
    {
        if (!Config.저장Location.IsNullOrEmpty())
        {
            try
            {
                저장LayoutManager.ImportLayout(Config.저장Location);
                Log(String.Format("가구 {0}개를 불러왔습니다.", Plugin.실내가구List.Count + Plugin.실외가구List.Count));

                if (CheckModeFor배치 적용Dyes())
                {
                    Plugin.MatchLayout();
                    Config.ResetRecord();
                    Plugin.배치 적용Dyes();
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

    private void Place가구sFromFile()
    {
        if (!Config.저장Location.IsNullOrEmpty())
        {
            try
            {
                저장LayoutManager.ImportLayout(Config.저장Location);
                Log(String.Format("가구 {0}개를 불러왔습니다.", Plugin.실내가구List.Count + Plugin.실외가구List.Count));

                if (CheckModeForLoad())
                {
                    Plugin.MatchLayout();
                    Config.ResetRecord();
                    Plugin.배치 적용Layout(true);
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

    private void Draw가구ListRegion()
    {
        ImGui.BeginChild("가구ListRegion");
        ImGui.PushStyleColor(ImGuiCol.Header, PURPLE_ALPHA);
        ImGui.PushStyleColor(ImGuiCol.HeaderHovered, PURPLE);
        ImGui.PushStyleColor(ImGuiCol.HeaderActive, PURPLE);

        var furnitureSections = new List<(string label, List<Housing가구> items, List<시설물> fixtures, bool unused)>
            {
                ("실내",Plugin.실내가구List, Plugin.Layout.interior시설물, false),
                ("실외",Plugin.실외가구List, Plugin.Layout.exterior시설물, false),
                ("미사용", Plugin.미사용가구List, new List<시설물>{ }, true)
            };

        foreach (var section in furnitureSections)
        {
            ImGui.PushID(section.label);

            if (ImGui.CollapsingHeader($"{section.label} 가구", ImGuiTreeNodeFlags.DefaultOpen))
            {
                if (section.unused) { Draw가구List(section.items, true); }
                else { Draw가구List(section.items); }
            }

            if (!section.unused)
            {
                if (ImGui.CollapsingHeader($"{section.label} 시설물", ImGuiTreeNodeFlags.DefaultOpen))
                {
                    Draw시설물List(section.fixtures);
                }
            }
            ImGui.PopID();
        }
        ImGui.PopStyleColor(3);
        ImGui.EndChild();
    }

    unsafe private void DrawGeneral설정tings()
    {
        if (ImGui.Checkbox("이전 염료 자동 선택", ref Config.SelectPreviousDye)) Config.저장();
        if (Config.ShowTooltips && ImGui.Is가구Hovered())
            ImGui.설정Tooltip("가구 염색 메뉴를 열 때 이전에 사용한 염료를 자동으로 선택합니다.\n염색을 진행하려면 직접 확인해야 합니다.");

        if (ImGui.Checkbox("염색 확인 자동 진행", ref Config.AutoConfirmDye)) Config.저장();
        if (Config.ShowTooltips && ImGui.Is가구Hovered())
            ImGui.설정Tooltip("염색할 때 '예' 버튼을 자동으로 누릅니다.");

        if (ImGui.Checkbox("희귀 염료 사용", ref Config.UseRareStains)) Config.저장();
        if (Config.ShowTooltips && ImGui.Is가구Hovered())
            ImGui.설정Tooltip("순백색, 제트 블랙 등의 희귀 염료도 사용할 수 있습니다.");

        //ImGui.BeginChild("설정tingsPanel", new Vector2(ImGui.GetContentRegionAvail().X, ImGui.GetFrameHeightWithSpacing() * 7));
        if (ImGui.Checkbox("가구 이름 표시", ref Config.DrawScreen)) Config.저장();
        if (Config.ShowTooltips && ImGui.Is가구Hovered())
            ImGui.설정Tooltip("화면에 가구 이름을 표시합니다.");

        //ImGui.SameLine();ImGui.Dummy(new Vector2(10, 0));ImGui.SameLine();

        if (ImGui.Checkbox("도움말 표시", ref Config.ShowTooltips)) Config.저장();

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
            var all가구sList = new Dictionary<string, int>();
            for (int i = 0; i < Plugin.실내가구List.Count(); i++)
            {
                var itemId = Plugin.실내가구List[i].가구Key.ToString();
                if (all가구sList.ContainsKey(itemId))
                {
                    all가구sList[itemId]++;
                }
                else
                {
                    all가구sList.Add(itemId, 1);
                }
            }
            for (int i = 0; i < Plugin.실외가구List.Count(); i++)
            {
                var itemId = Plugin.실외가구List[i].가구Key.ToString();
                if (all가구sList.ContainsKey(itemId))
                {
                    all가구sList[itemId]++;
                }
                else
                {
                    all가구sList.Add(itemId, 1);
                }
            }
            Utils.TeamcraftExport(all가구sList);
        },
        Config.저장Location.IsNullOrEmpty(),
        "가구 목록을 Teamcraft로 가져올 수 있는 링크를 생성합니다.",
        ImGui.GetContentRegionAvail().X);
        if (Config.저장Location.IsNullOrEmpty())
        {
            if (Config.ShowTooltips && ImGui.Is가구Hovered(ImGuiHoveredFlags.AllowWhenDisabled))
            {
                ImGui.설정Tooltip("내보낼 파일이 선택되지 않았습니다.");
            }
        }

        ImGui.Text("배치 간격");

        ImGui.Dummy(new Vector2(5, 0)); ImGui.SameLine();
        ImGui.Push가구Width(60);
        if (ImGui.InputInt("ms", ref Config.LoadInterval))
        {
            Config.저장();
        }
        ImGui.Pop가구Width();
        if (Config.ShowTooltips && ImGui.Is가구Hovered()) ImGui.설정Tooltip("배치 정보를 적용할 때 가구를 하나씩 배치하는 간격입니다. 너무 짧게 설정하면(예: 200ms) 일부 가구 배치가 누락될 수 있습니다.");

        ImGui.Dummy(new Vector2(10, 0));

        if (hasFloors)
        {
            ImGui.Text("적용할 층");
            float height = ImGui.GetFrameHeightWithSpacing() * 3 + ImGui.GetStyle().WindowPadding.Y;
            float width = 120;
            ImGui.BeginChild("FloorSelection", new Vector2(width, height), true, ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse);
            //if (ImGui.CollapsingHeader("적용할 층")){
            if (Memory.Instance.HasUpperFloor() && ImGui.Checkbox("2층", ref Config.UpperFloor)) Config.저장();
            if (ImGui.Checkbox("1층", ref Config.GroundFloor)) Config.저장();
            if (ImGui.Checkbox("지하", ref Config.지하)) Config.저장();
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
            string saveName = Config.저장Location.IsNullOrEmpty()
                ? "save"
                : Path.GetFileNameWithoutExtension(Config.저장Location);

            FileDialogManager.OpenFileDialog("배치 파일 선택", ".json", (ok, res) =>
            {
                if (!ok) return;
                Config.저장Location = res.FirstOrDefault("");
                Config.저장();
                LoadLayoutFromFile();
            }, 1, Path.GetDirectoryName(Config.저장Location));
        },
        false,
        "열 파일을 선택합니다.",
        menuDimensions.X);

        DrawMainMenuButton("배치 적용", () =>
        {
            Config.저장();
            LoadLayoutFromFile(true);
        },
        Config.저장Location.IsNullOrEmpty(),
        "현재 파일 위치의 배치 정보를 적용합니다.",
        menuDimensions.X);

        var ctrlKeyPressed = ImGui.GetIO().KeyCtrl;
        var dyeing가구s = ReMakePlacePlugin.CurrentlyDyeing가구s;

        DrawMainMenuButton(dyeing가구s ? "염색 중지" : "배치 적용 Dyes", () =>
        {
            if (dyeing가구s)
            {
                Plugin.StopDyeing가구s();
            }
            else
            {
                Config.저장();
                배치 적용DyesFromFile();
            }
        },
        dyeing가구s ? false : (Config.저장Location.IsNullOrEmpty() || !ctrlKeyPressed),
        dyeing가구s ? "가구 염색 작업을 중지합니다." :
            (ctrlKeyPressed ? "염색을 적용합니다. 가구 염색 창이 열려 있어야 합니다." : "염색을 적용하려면 Ctrl 키를 누르세요."),
        menuDimensions.X);

        //DrawMainMenuButton("가구 배치", () =>
        //{
        //    Config.저장();
        //    Log($"Number of 가구s interior {Plugin.실내가구List.Count}");
        //    //ReMakePlacePlugin.Place가구Internal();
        //    //Place가구sFromFile();
        //},
        //Config.저장Location.IsNullOrEmpty(),
        //"소지품 및 보관함의 가구를 배치합니다.",
        //menuDimensions.X);

        DrawMainMenuButton("다른 이름으로 저장", () =>
        {
            if (CheckModeFor저장())
            {
                string saveName = Config.저장Location.IsNullOrEmpty()
                    ? "save"
                    : Path.GetFileNameWithoutExtension(Config.저장Location);

                FileDialogManager.저장FileDialog("저장 위치 선택", ".json", saveName, "json", (ok, res) =>
                {
                    if (!ok) return;
                    Config.저장Location = res;
                    Config.저장();
                    저장LayoutToFile();
                }, Path.GetDirectoryName(Config.저장Location));
            }
        },
        false,
        "배치 정보를 새 파일로 저장합니다.",
        menuDimensions.X);

        DrawMainMenuButton("저장",
            저장LayoutToFile,
            Config.저장Location.IsNullOrEmpty(),
            "저장 layout to current file location",
            menuDimensions.X);
    }

    private void DrawMainMenuButton(string label, System.Action onClick, bool disabled = false, string? tooltip = null, float width = 100)
    {
        float height = ImGui.GetFrameHeight();

        ImGui.BeginDisabled(disabled);
        if (ImGui.Button(label, new Vector2(width, height)) && !disabled)
            onClick();
        ImGui.EndDisabled();

        if (!string.IsNullOrEmpty(tooltip) && ImGui.Is가구Hovered(ImGuiHoveredFlags.AllowWhenDisabled))
            ImGui.설정Tooltip(tooltip);
    }


    private void DrawRow(int i, Housing가구 housing가구, bool show설정Position = true, int childIndex = -1)
    {
        ImGui.TableNextColumn();
        if (show설정Position)
        {
            string uniqueID = childIndex == -1 ? i.ToString() : i.ToString() + "_" + childIndex.ToString();
            bool noMatch = housing가구.가구Struct == IntPtr.Zero;

            if (!noMatch)
            {
                ImGui.PushStyleVar(ImGuiStyleVar.CellPadding, new Vector2(0.0f, 0.0f));
                ImGui.PushStyleVar(ImGuiStyleVar.SelectableTextAlign, new Vector2(0.5f, 0.5f));
                if (ImGui.Button("설정" + "##" + uniqueID))
                {
                    Plugin.MatchLayout();

                    if (housing가구.가구Struct != IntPtr.Zero)
                    {
                        설정가구Position(housing가구);
                    }
                    else
                    {
                        LogError($"{housing가구.Name}의 위치를 설정할 수 없습니다.");
                    }
                }
                ImGui.PopStyleVar(2);
            }
            ImGui.TableNextColumn();
        }

        var displayName = housing가구.Name;

        if (Svc.Data.GetExcelSheet<가구>().TryGetRow(housing가구.가구Key, out var item))
        {
            DrawIcon(item.Icon, new Vector2(20, 20));
            ImGui.SameLine();
        }

        if (housing가구.가구Struct == IntPtr.Zero)
        {
            ImGui.PushStyleColor(ImGuiCol.Text, new Vector4(0.5f, 0.5f, 0.5f, 1));
        }
        ImGui.Text(displayName);
        if (ImGui.Is가구Clicked()) ImGui.설정ClipboardText(displayName);
        ImGui.TableNextColumn();

        if (!housing가구.CorrectLocation) ImGui.PushStyleColor(ImGuiCol.Text, new Vector4(0.5f, 0.5f, 0.5f, 1));
        string posText = $"{housing가구.X:0.0###}, {housing가구.Y:0.0###}, {housing가구.Z:0.0###}";
        float posX = (ImGui.GetCursorPosX() + ImGui.GetColumnWidth() - ImGui.CalcTextSize(posText).X - ImGui.GetScrollX());
        if (posX > ImGui.GetCursorPosX())
            ImGui.설정CursorPosX(posX);
        ImGui.Text(posText);
        if (!housing가구.CorrectLocation) ImGui.PopStyleColor();
        ImGui.TableNextColumn();

        if (!housing가구.Correct회전) ImGui.PushStyleColor(ImGuiCol.Text, new Vector4(0.5f, 0.5f, 0.5f, 1));
        string rotateText = $"{Utils.radToDeg(housing가구.Rotate):0.00##}";
        posX = (ImGui.GetCursorPosX() + ImGui.GetColumnWidth() - ImGui.CalcTextSize(rotateText).X - ImGui.GetScrollX());
        if (posX > ImGui.GetCursorPosX())
            ImGui.설정CursorPosX(posX);
        ImGui.Text(rotateText);
        if (!housing가구.Correct회전) ImGui.PopStyleColor();
        ImGui.TableNextColumn();

        var stain = Svc.Data.GetExcelSheet<Stain>().GetRowOrDefault(housing가구.Stain);
        var colorName = stain?.Name;

        if (housing가구.Stain != 0)
        {
            Utils.StainButton("dye_" + i, stain.Value, new Vector2(20));
            ImGui.SameLine();

            if (!housing가구.DyeMatch) ImGui.PushStyleColor(ImGuiCol.Text, new Vector4(0.5f, 0.5f, 0.5f, 1));
            ImGui.Text($"{colorName}");
            if (!housing가구.DyeMatch) ImGui.PopStyleColor();
        }
        else if (housing가구.Material가구Key != 0)
        {
            if (Svc.Data.GetExcelSheet<가구>().TryGetRow(housing가구.Material가구Key, out var mitem))
            {
                if (!housing가구.DyeMatch) ImGui.PushStyleColor(ImGuiCol.Text, new Vector4(0.5f, 0.5f, 0.5f, 1));
                DrawIcon(mitem.Icon, new Vector2(20, 20));
                ImGui.SameLine();
                ImGui.Text(mitem.Name.ToString());
                if (!housing가구.DyeMatch) ImGui.PopStyleColor();
            }
        }
    }

    private void Draw시설물List(List<시설물> fixtureList)
    {
        try
        {
            if (ImGui.Button("비우기"))
            {
                fixtureList.비우기();
                Config.저장();
            }

            if (ImGui.BeginTable("시설물List", 3, ImGuiTableFlags.Borders | ImGuiTableFlags.RowBg | ImGuiTableFlags.Resizable))
            {
                ImGui.Table설정upColumn("층", ImGuiTableColumnFlags.None, 2);
                ImGui.Table설정upColumn("시설물", ImGuiTableColumnFlags.None, 1);
                ImGui.Table설정upColumn("가구", ImGuiTableColumnFlags.None, 5);
                ImGui.TableHeadersRow();

                foreach (var fixture in fixtureList)
                {
                    ImGui.TableNextRow();
                    ImGui.TableNextColumn();
                    ImGui.Text(fixture.level);

                    ImGui.TableNextColumn();
                    ImGui.Text(fixture.type);

                    ImGui.TableNextColumn();
                    if (Svc.Data.GetExcelSheet<가구>().TryGetRow(fixture.itemId, out var item))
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

    private void Draw가구List(List<Housing가구> itemList, bool is미사용 = false)
    {
        if (ImGui.Button("정렬"))
        {
            itemList.정렬((x, y) =>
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
            Config.저장();
        }
        ImGui.SameLine();
        if (ImGui.Button("비우기"))
        {
            itemList.비우기();
            Config.저장();
        }
        ImGui.SameLine();
        if (IconTextButton(FontAwesomeIcon.SyncAlt, "새로고침"))
        {
            LoadLayoutFromFile();
        }

        // name, position, r, color, set
        int columns = is미사용 ? 4 : 5;


        if (ImGui.BeginTable("가구List", columns, ImGuiTableFlags.Borders | ImGuiTableFlags.RowBg | ImGuiTableFlags.Resizable | ImGuiTableFlags.SizingStretchProp | ImGuiTableFlags.Reorderable))
        {
            if (!is미사용)
            {
                ImGui.Table설정upColumn("설정", ImGuiTableColumnFlags.WidthFixed | ImGuiTableColumnFlags.NoResize, 25f * ImGuiHelpers.GlobalScale); // Making this fixed with can render it truncated and unreadable on higher scalings
            }

            // Stretch columns with relative weights
            ImGui.Table설정upColumn("가구", ImGuiTableColumnFlags.WidthStretch, 1.8f);           // Wider
            ImGui.Table설정upColumn("위치 (X,Y,Z)", ImGuiTableColumnFlags.WidthStretch, 1.5f);
            ImGui.Table설정upColumn("회전", ImGuiTableColumnFlags.WidthStretch, 0.5f);
            ImGui.Table설정upColumn("염료/재질", ImGuiTableColumnFlags.WidthStretch, 1.0f);

            ImGui.TableHeadersRow();

            for (int i = 0; i < itemList.Count(); i++)
            {
                var housing가구 = itemList[i];

                ImGui.TableNextRow();
                DrawRow(i, housing가구, !is미사용);
                if (housing가구.가구Struct == IntPtr.Zero)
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
            Draw가구OnScreen();
    }

    private unsafe void Draw가구OnScreen()
    {

        if (Memory.Instance == null) return;

        var itemList = Memory.Instance.GetCurrentTerritory() == Memory.HousingArea.Indoors ? Plugin.실내가구List : Plugin.실외가구List;

        for (int i = 0; i < itemList.Count(); i++)
        {
            var player = Svc.Objects.LocalPlayer;
            if (player == null) return;
            var playerPos = player.Position;
            var housing가구 = itemList[i];

            if (housing가구.가구Struct == IntPtr.Zero) continue;

            var itemStruct = (Housing가구Struct*)housing가구.가구Struct;

            var itemPos = new Vector3(itemStruct->Position.X, itemStruct->Position.Y, itemStruct->Position.Z);
            if (Config.HiddenScreen가구History.IndexOf(i) >= 0) continue;
            if (Config.DrawDistance > 0 && (playerPos - itemPos).Length() > Config.DrawDistance)
                continue;
            var displayName = housing가구.Name;
            if (Svc.GameGui.WorldToScreen(itemPos, out var screenCoords))
            {
                ImGui.PushID("Housing가구Window" + i);
                ImGui.설정NextWindowPos(new Vector2(screenCoords.X, screenCoords.Y));
                ImGui.설정NextWindowBgAlpha(0.8f);
                if (ImGui.Begin("Housing가구" + i,
                    ImGuiWindowFlags.NoDecoration |
                    ImGuiWindowFlags.AlwaysAutoResize |
                    ImGuiWindowFlags.No저장d설정tings | ImGuiWindowFlags.NoMove |
                    ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoNav))
                {

                    ImGui.Text(displayName);

                    ImGui.SameLine();

                    if (ImGui.Button("설정" + "##Screen가구" + i.ToString()))
                    {
                        if (!Memory.Instance.CanEdit가구())
                        {
                            LogError("가구 배치 조정 모드가 아닐 때는 위치를 설정할 수 없습니다.");
                            continue;
                        }

                        설정가구Position(housing가구);
                        Config.HiddenScreen가구History.Add(i);
                        Config.저장();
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