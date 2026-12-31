using System.Windows;
using System.Windows.Media;

namespace Architecture4D.App.Icons;

/// <summary>
/// The architectural icons, drawn in the same hand-built style and palette as Civil Survey 4D's set
/// (24×24 canvas, gradient fills, strokes from the deep end of each hue). Each building category
/// owns a hue: walls and structure grey-blue, openings ice, interiors amber, systems gold, as-built
/// violet, rendering coral.
/// </summary>
public partial class VxIcon
{
    private static readonly Brush Wood     = F("#C98E52");
    private static readonly Brush WoodFil  = G("#E7B77E", "#B57A3E");
    private static readonly Brush Wall     = F("#AEB8C4");
    private static readonly Brush WallFil  = G("#8E9AA8", "#5E6A78");
    private static readonly Brush Roofing  = G("#6C7686", "#3B4350");

    private bool BuildArchitectural()
    {
        switch (Kind)
        {
            // ---- modify: a grey-blue wall piece and its accent-coloured result
            case "ArchMove":
                P("M3,8 L11,8 L11,12 L3,12 Z", null, Wall, 1.2);
                P("M12,13 L20,13 L20,17 L12,17 Z", WallFil, Wall, 1.3);
                P("M7,12.5 L15,12.5", null, Accent, 1.8);
                P("M12.6,10.2 L15.4,12.5 L12.6,14.8", null, Accent, 1.8);
                P("M16,3 L16,8 M13.5,5.5 L18.5,5.5", null, AccentDeep, 1.4);
                return true;
            case "ArchCopy":
                P("M3,5 L13,5 L13,10 L3,10 Z", WallFil, Wall, 1.3);
                P("M10,14 L20,14 L20,19 L10,19 Z", WallFil, Wall, 1.3);
                P("M8,10.5 L13,13.5", null, Accent, 1.8);
                P("M18,3 L18,9 M15,6 L21,6", null, Accent, 1.8);
                return true;
            case "ArchRotate":
                P("M4,19 L14,19 L14,15 L4,15 Z", WallFil, Wall, 1.3);
                P("M5.5,13 L13,5.5", null, Wall, 3.2);
                P("M17.5,17 a10,10 0 0 0 -4,-11", null, Accent, 1.8);
                P("M11.4,4.6 L13.6,6.1 L12.8,8.6", null, Accent, 1.8);
                AddDot(new Point(4.5, 17), AccentDeep, 1.6);
                return true;
            case "ArchMirror":
                P("M12,2.5 L12,21.5", null, Accent, 1.4);
                P("M3,7 L9.5,7 L9.5,17 L3,13 Z", WallFil, Wall, 1.2);
                P("M21,7 L14.5,7 L14.5,17 L21,13 Z", null, Wall, 1.2);
                P("M8,4 a5,3 0 0 1 8,0", null, AccentDeep, 1.3);
                P("M14.6,2.6 L16.1,4.1 L14.4,5.2", null, AccentDeep, 1.3);
                return true;
            case "ArchAlign":
                P("M5,3 L5,21", null, Accent, 1.6);
                P("M9,6 L19,6 L19,10 L9,10 Z", null, Wall, 1.2);
                P("M5,14 L15,14 L15,18 L5,18 Z", WallFil, Wall, 1.3);
                P("M12,8 L7.5,8 M9.5,6.2 L7.3,8 L9.5,9.8", null, AccentDeep, 1.4);
                return true;
            case "ArchArray":
                foreach (double x in new[] { 3.0, 9.5, 16.0 })
                    P($"M{x},9 L{x + 5},9 L{x + 5},15 L{x},15 Z", x == 3.0 ? WallFil : null, Wall, 1.2);
                P("M4,19.5 L20,19.5", null, Accent, 1.6);
                P("M4,18 L4,21 M20,18 L20,21", null, Accent, 1.4);
                return true;
            case "ArchWall":
                AddFace(new[] { new Point(3, 9), new Point(15, 5), new Point(21, 8), new Point(9, 12) }, IsoTop, Wall, 1.1, false);
                AddFace(new[] { new Point(3, 9), new Point(9, 12), new Point(9, 20), new Point(3, 17) }, IsoLeft, Wall, 1.1, false);
                AddFace(new[] { new Point(9, 12), new Point(21, 8), new Point(21, 16), new Point(9, 20) }, WallFil, Wall, 1.1, false);
                return true;
            case "ArchDoor":
                P("M5,21 L5,3.5 L17,3.5 L17,21", null, Wall, 1.5);
                P("M7,21 L7,5.5 L14.5,7 L14.5,21 Z", WoodFil, Wood, 1.2);
                AddDot(new Point(13, 13.5), Gold, 1.8);
                P("M3,21 L21,21", null, EdgeDeep, 1.4);
                return true;
            case "ArchWindow":
                P("M4,4 L20,4 L20,20 L4,20 Z", IceFil, Ice, 1.5);
                P("M12,4 L12,20 M4,12 L20,12", null, White, 1.4);
                P("M2.5,21 L21.5,21", null, EdgeDeep, 1.6);
                return true;
            case "ArchColumn":
                P("M8,6 L16,6 L16,19 L8,19 Z", WallFil, Wall, 1.2);
                P("M6,3.5 L18,3.5 L18,6 L6,6 Z M6,19 L18,19 L18,21 L6,21 Z", IsoTop, Wall, 1.1);
                return true;
            case "ArchBeam":
                P("M2.5,9 L21.5,9 L21.5,15 L2.5,15 Z", WoodFil, Wood, 1.2);
                P("M4,15 L4,21 M20,15 L20,21", null, Wall, 2);
                return true;
            case "ArchFloor":
                AddFace(new[] { new Point(2.5, 13), new Point(12, 8), new Point(21.5, 13), new Point(12, 18) }, WoodFil, Wood, 1.2, false);
                P("M2.5,13 L2.5,15.5 L12,20.5 L21.5,15.5 L21.5,13", null, Wood, 1.2);
                P("M7,10.5 L16.5,15.5 M9.5,9.3 L19,14.2", null, F("#88FFFFFF"), 0.8);
                return true;
            case "ArchCeiling":
                AddFace(new[] { new Point(2.5, 7), new Point(12, 3), new Point(21.5, 7), new Point(12, 11) }, PaperFil, EdgeDeep, 1.1, false);
                AddDot(new Point(12, 7), Gold, 2.4);
                P("M12,11 L12,15", null, GoldDeep, 1);
                P("M8,21 L16,21", null, Dim, 1.2);
                return true;
            case "ArchRoof":
                P("M2,14 L12,5 L22,14 Z", Roofing, Wall, 1.3);
                P("M5,14 L5,21 L19,21 L19,14", null, Wall, 1.3);
                P("M10,21 L10,17 L14,17 L14,21", WoodFil, Wood, 1);
                return true;
            case "ArchRoofEdge":
                P("M2,15 L8,6 L16,6 L22,15 Z", Roofing, Wall, 1.2);
                P("M16,6 L22,15", null, Accent, 2.2);
                P("M4,15 L4,21 L20,21 L20,15", null, Wall, 1.2);
                return true;
            case "ArchCourtyard":
                P("M2.5,5 L21.5,5 L21.5,19 L2.5,19 Z", Roofing, Wall, 1.2);
                P("M8,9.5 L16,9.5 L16,14.5 L8,14.5 Z", F("#FF8FD6A0"), Green, 1.1);
                P("M2.5,5 L8,9.5 M21.5,5 L16,9.5 M21.5,19 L16,14.5 M2.5,19 L8,14.5", null, F("#66FFFFFF"), 0.8);
                return true;
            case "ArchDormer":
                P("M2,20 L12,6 L22,20 Z", Roofing, Wall, 1.2);
                P("M9,17 L9,12.5 L15,12.5 L15,17 Z", PaperFil, Wall, 1.0);
                P("M8,13 L12,9.5 L16,13", null, Wall, 1.3);
                P("M10.5,13.8 L13.5,13.8 L13.5,16.2 L10.5,16.2 Z", null, Accent, 0.9);
                return true;
            case "ArchFraming":
                P("M3,4 L21,4 L21,5.5 L3,5.5 Z M3,6 L21,6 L21,7.5 L3,7.5 Z M3,19 L21,19 L21,20.5 L3,20.5 Z", WoodFil, Wood, 0.8);
                P("M3.5,7.5 L5,7.5 L5,19 L3.5,19 Z M9,7.5 L10.5,7.5 L10.5,19 L9,19 Z M14.5,7.5 L16,7.5 L16,19 L14.5,19 Z M19.5,7.5 L21,7.5 L21,19 L19.5,19 Z", WoodFil, Wood, 0.8);
                P("M10.5,9.5 L14.5,9.5 L14.5,11.5 L10.5,11.5 Z", AccentSoft, Accent, 0.8);
                return true;
            case "ArchSelect":
                P("M6,3 L6,19 L10,15 L13,21.5 L15.5,20.4 L12.6,14 L18,14 Z", White, Ink, 1.2);
                return true;
            case "ArchSelectBox":
                P("M3.5,4 L16,4 L16,14 L3.5,14 Z", AccentSoft, Accent, 1.2);
                P("M13,11 L13,21 L15.6,18.4 L17.6,22.5 L19.2,21.7 L17.2,17.7 L20.8,17.7 Z", White, Ink, 1.0);
                return true;
            case "ArchLasso":
                P("M4,10 C4,5 11,3 15,4.5 C19.5,6 20.5,10.5 17,13 C14,15 8,15 6,13.5 C5,12.8 4.5,12 6,11", null, Accent, 1.5);
                P("M6,11 C7.5,14 6,17 7.5,20.5", null, Ink, 1.3);
                return true;
            case "ArchSelectSimilar":
                P("M3,6 L10,6 L10,12 L3,12 Z", AccentSoft, Accent, 1.1);
                P("M14,6 L21,6 L21,12 L14,12 Z", AccentSoft, Accent, 1.1);
                P("M8.5,14 L15.5,14 L15.5,20 L8.5,20 Z", AccentSoft, Accent, 1.1);
                P("M10,9 L14,9", null, Ink, 1.0);
                return true;
            case "ArchSelectAll":
                P("M3.5,3.5 L20.5,3.5 L20.5,20.5 L3.5,20.5 Z", null, Accent, 1.2);
                P("M6,6 L11,6 L11,11 L6,11 Z M13,6 L18,6 L18,11 L13,11 Z M6,13 L11,13 L11,18 L6,18 Z M13,13 L18,13 L18,18 L13,18 Z", AccentSoft, Accent, 0.9);
                return true;
            case "ArchSelectNone":
                P("M4,4 L20,4 L20,20 L4,20 Z", null, Wall, 1.1);
                P("M8,8 L16,16 M16,8 L8,16", null, F("#FFE5484D"), 1.8);
                return true;
            case "ArchStorefront":
                P("M2.5,4 L21.5,4 L21.5,20.5 L2.5,20.5 Z", IceFil, F("#FF8A9096"), 1.6);
                P("M8.8,4 L8.8,20.5 M15.2,4 L15.2,20.5 M2.5,9 L8.8,9 M15.2,9 L21.5,9", null, F("#FF8A9096"), 1.4);
                P("M9.6,9 L14.4,9 L14.4,20.5 L9.6,20.5 Z", null, F("#FF5F666C"), 1.1);
                P("M10.6,14.5 L13.4,14.5", null, F("#FFC9CCCE"), 1.2);
                return true;
            case "ArchTree":
                P("M11,14 L13,14 L13,21.5 L11,21.5 Z", F("#FF5A4636"), F("#FF5A4636"), 0.8);
                AddDot(new Point(12, 9), F("#FF4E7A35"), 7);
                AddDot(new Point(8.5, 11), F("#FF4E7A35"), 4.2); AddDot(new Point(15.5, 11), F("#FF2F5527"), 4.2);
                return true;
            case "ArchShrub":
                AddDot(new Point(8, 15), F("#FF4E7A35"), 4.5); AddDot(new Point(15, 15), F("#FF2F5527"), 5); AddDot(new Point(11.5, 11.5), F("#FF4E7A35"), 4.5);
                P("M2.5,20.5 L21.5,20.5", null, EdgeDeep, 1.4);
                return true;
            case "ArchGrass":
                P("M12,20.5 L6,6 M12,20.5 L9,4 M12,20.5 L12,3 M12,20.5 L15,4 M12,20.5 L18,6 M12,20.5 L4,10 M12,20.5 L20,10", null, F("#FF7C9A48"), 1.4);
                return true;
            case "ArchBoulder":
                P("M4,19 L6,12 L11,8 L17,9 L20,14 L19,19 Z", F("#FFA3998A"), EdgeDeep, 1.2);
                P("M2.5,19.5 L21.5,19.5", null, EdgeDeep, 1.2);
                return true;
            case "ArchPlantRow":
                AddDot(new Point(5, 12), F("#FF4E7A35"), 3.2); AddDot(new Point(12, 12), F("#FF4E7A35"), 3.2); AddDot(new Point(19, 12), F("#FF4E7A35"), 3.2);
                P("M3,18 L21,18 M3,16.5 L3,19.5 M21,16.5 L21,19.5", null, Accent, 1.1);
                return true;
            case "ArchMassPlant":
                P("M3,5 L21,4 L20,20 L4,19 Z", null, Accent, 1.0);
                AddDot(new Point(7, 8), F("#FF4E7A35"), 2.2); AddDot(new Point(13, 7.5), F("#FF2F5527"), 2.2); AddDot(new Point(17.5, 10), F("#FF4E7A35"), 2.2);
                AddDot(new Point(9, 13.5), F("#FF2F5527"), 2.2); AddDot(new Point(15, 15), F("#FF4E7A35"), 2.2); AddDot(new Point(7.5, 17), F("#FF4E7A35"), 2.2);
                return true;
            case "ArchLawn":
                P("M3,7 L21,7 L21,19 L3,19 Z", F("#FF7C9A48"), F("#FF4E7A35"), 1.2);
                P("M6,15 L7,12 L8,15 M11,13 L12,10 L13,13 M16,16 L17,13 L18,16", null, F("#FF2F5527"), 1.0);
                return true;
            case "ArchBed":
                P("M3,9 L21,9 L21,19 L3,19 Z", F("#FF5B4232"), F("#FF8A9096"), 1.6);
                AddDot(new Point(8, 13.5), F("#FF4E7A35"), 2.6); AddDot(new Point(15, 14), F("#FF2F5527"), 3);
                return true;
            case "ArchPaving":
                P("M3,5 L21,5 L21,19 L3,19 Z", F("#FF9C5A45"), EdgeDeep, 1.0);
                P("M3,9.7 L21,9.7 M3,14.3 L21,14.3 M9,5 L9,9.7 M15,5 L15,9.7 M6,9.7 L6,14.3 M12,9.7 L12,14.3 M18,9.7 L18,14.3 M9,14.3 L9,19 M15,14.3 L15,19", null, F("#FFE8D7C8"), 0.9);
                return true;
            case "ArchGravel":
                P("M3,7 L21,7 L21,19 L3,19 Z", F("#FFC9BFAE"), EdgeDeep, 1.0);
                AddDot(new Point(7, 11), F("#FF8D877E"), 1.1); AddDot(new Point(12, 14), F("#FF8D877E"), 1.1); AddDot(new Point(17, 10), F("#FF8D877E"), 1.1);
                AddDot(new Point(9, 16.5), F("#FF8D877E"), 1.1); AddDot(new Point(15, 17), F("#FF8D877E"), 1.1);
                return true;
            case "ArchPath":
                P("M8,21 C8,14 16,12 16,3 M14,21 C14,15 21,13 21,3", null, EdgeDeep, 1.4);
                P("M2,21 C2,13 11,10 11,3", null, F("#FF7C9A48"), 1.4);
                return true;
            case "ArchPlantSchedule":
                P("M4,3.5 L16,3.5 L20,7.5 L20,20.5 L4,20.5 Z", PaperFil, EdgeDeep, 1.1);
                AddDot(new Point(8, 9.5), F("#FF4E7A35"), 1.8); AddDot(new Point(8, 13.5), F("#FF4E7A35"), 1.8); AddDot(new Point(8, 17.5), F("#FF4E7A35"), 1.8);
                P("M11,9.5 L17,9.5 M11,13.5 L17,13.5 M11,17.5 L15,17.5", null, Ink, 1.1);
                return true;
            case "ArchTerrain":
                P("M2,19 C6,12 9,15 12,10 C15,6 18,9 22,7 L22,21 L2,21 Z", F("#FF7C9A48"), EdgeDeep, 1.0);
                P("M2,16 C6,10 10,12 13,7 M5,21 C8,15 12,17 16,11 C18,9 20,11 22,10", null, F("#FF2F5527"), 0.8);
                return true;
            case "ArchSurveyImport":
                P("M4,3.5 L15,3.5 L19,7.5 L19,20.5 L4,20.5 Z", PaperFil, EdgeDeep, 1.0);
                P("M7,10 L9,12 M9,10 L7,12 M12,14 L14,16 M14,14 L12,16 M7,17 L9,19 M9,17 L7,19", null, Accent, 1.0);
                return true;
            case "ArchPad":
                P("M2,19 L7,13 L17,13 L22,19 Z", F("#FFC9A97C"), EdgeDeep, 1.0);
                P("M7,13 L17,13", null, Ink, 1.6);
                P("M2,19 C5,17 8,18 12,17 C16,16 19,18 22,17", null, F("#FF4E7A35"), 0.9);
                return true;
            case "ArchSpot":
                P("M5,15 L11,15 M8,12 L8,18", null, Ink, 1.3);
                P("M12,9 L21,9", null, Accent, 1.4);
                P("M12,12 L19,12", null, F("#FF8A9096"), 1.0);
                return true;
            case "ArchSlopeArrow":
                P("M3,7 L19,17", null, Ink, 1.4);
                P("M19,17 L13.5,16.5 M19,17 L16.5,12", null, Ink, 1.4);
                P("M2,20 L22,20", null, F("#FF4E7A35"), 1.0);
                return true;
            case "ArchEarthwork":
                P("M2,14 C6,9 10,9 12,14 C14,19 18,19 22,14", null, EdgeDeep, 1.2);
                P("M3,13 C6,9.5 9.5,9.5 11.5,13.5 Z", F("#FFC0504D"), null, 0);
                P("M12.5,14.5 C14.5,18.5 18,18.5 21,14.5 Z", F("#FF4A90D9"), null, 0);
                return true;
            case "ArchSpray":
                AddDot(new Point(12, 18), F("#FF4A90D9"), 2);
                P("M12,16 L5,6 M12,16 L9,4 M12,16 L15,4 M12,16 L19,6", null, F("#FF4A90D9"), 1.0);
                P("M2.5,20.5 L21.5,20.5", null, EdgeDeep, 1.2);
                return true;
            case "ArchRotor":
                P("M12,12 m-8,0 a8,8 0 1,0 16,0 a8,8 0 1,0 -16,0", null, F("#FF4A90D9"), 1.1);
                P("M6.5,6.5 L17.5,17.5 M6.5,17.5 L17.5,6.5", null, Ink, 1.2);
                return true;
            case "ArchBubbler":
                P("M12,5 L6,17 L18,17 Z", null, F("#FF4A90D9"), 1.4);
                AddDot(new Point(12, 13.5), F("#FF4A90D9"), 1.6);
                return true;
            case "ArchHeadLayout":
                P("M3,5 L21,5 L21,19 L3,19 Z", F("#FF7C9A48"), EdgeDeep, 1.0);
                P("M3,12 A7,7 0 0,0 10,5 M21,12 A7,7 0 0,1 14,5 M3,12 A7,7 0 0,1 10,19 M21,12 A7,7 0 0,0 14,19", null, F("#FF4A90D9"), 0.9);
                AddDot(new Point(3, 5), F("#FF4A90D9"), 1.3); AddDot(new Point(21, 5), F("#FF4A90D9"), 1.3); AddDot(new Point(3, 19), F("#FF4A90D9"), 1.3); AddDot(new Point(21, 19), F("#FF4A90D9"), 1.3);
                return true;
            case "ArchTreeBubblers":
                P("M11,13 L13,13 L13,20 L11,20 Z", F("#FF5A4636"), null, 0);
                AddDot(new Point(12, 8.5), F("#FF4E7A35"), 5.5);
                P("M6,21 L4,17 L8,17 Z M18,21 L16,17 L20,17 Z", null, F("#FF4A90D9"), 1.1);
                return true;
            case "ArchLateral":
                P("M3,18 L21,18 M8,18 L8,10 M15,18 L15,8", null, F("#FF8A9096"), 1.6);
                AddDot(new Point(8, 9), F("#FF4A90D9"), 1.6); AddDot(new Point(15, 7), F("#FF4A90D9"), 1.6); AddDot(new Point(21, 18), F("#FF4A90D9"), 1.6);
                return true;
            case "ArchMainline":
                P("M2,12 L22,12", null, Ink, 3.0);
                P("M6,9 L6,15 M18,9 L18,15", null, F("#FF8A9096"), 1.2);
                return true;
            case "ArchDripLine":
                P("M3,5 L21,5 L21,19 L3,19 Z", F("#FF5B4232"), EdgeDeep, 1.0);
                P("M5,9 L19,9 M5,12 L19,12 M5,15 L19,15", null, F("#FF1E1F21"), 1.0);
                AddDot(new Point(8, 9), F("#FF4A90D9"), 0.9); AddDot(new Point(14, 12), F("#FF4A90D9"), 0.9); AddDot(new Point(10, 15), F("#FF4A90D9"), 0.9);
                return true;
            case "ArchValve":
                P("M4,8 L20,8 L20,18 L4,18 Z", F("#FF3F6B3A"), EdgeDeep, 1.0);
                P("M4,8 L20,18", null, F("#FFE8EDE6"), 1.0);
                return true;
            case "ArchController":
                P("M6,3.5 L18,3.5 L18,20.5 L6,20.5 Z", F("#FF8C9196"), EdgeDeep, 1.0);
                P("M8,6 L16,6 L16,10 L8,10 Z", F("#FF1E2A33"), null, 0);
                AddDot(new Point(9.5, 14), F("#FF4A90D9"), 1); AddDot(new Point(12, 14), F("#FF4A90D9"), 1); AddDot(new Point(14.5, 14), F("#FF4A90D9"), 1);
                return true;
            case "ArchBackflow":
                P("M5,21 L5,10 L19,10 L19,21", null, F("#FFB5964E"), 2.2);
                P("M9,7 L15,7 L15,12 L9,12 Z", F("#FFB5964E"), EdgeDeep, 1.0);
                return true;
            case "ArchSizePipes":
                P("M3,7 L21,7", null, F("#FF8A9096"), 3.6);
                P("M3,13 L21,13", null, F("#FF8A9096"), 2.4);
                P("M3,18 L21,18", null, F("#FF8A9096"), 1.3);
                return true;
            case "ArchIrrigationSchedule":
                P("M4,3.5 L16,3.5 L20,7.5 L20,20.5 L4,20.5 Z", PaperFil, EdgeDeep, 1.1);
                AddDot(new Point(8, 9.5), F("#FF4A90D9"), 1.6); AddDot(new Point(8, 13.5), F("#FF4A90D9"), 1.6); AddDot(new Point(8, 17.5), F("#FF4A90D9"), 1.6);
                P("M11,9.5 L17,9.5 M11,13.5 L17,13.5 M11,17.5 L15,17.5", null, Ink, 1.1);
                return true;
            case "ArchCoordinates":
                P("M3,21 L3,3 M3,21 L21,21", null, Ink, 1.3);
                P("M3,3 L1.5,6 M3,3 L4.5,6 M21,21 L18,19.5 M21,21 L18,22.5", null, Ink, 1.1);
                P("M7,7 L19,7 L19,17 L7,17 Z", null, F("#FF8A9096"), 0.8);
                AddDot(new Point(13, 12), F("#FF4FC3F7"), 2.2);
                return true;
            case "ArchSetCenter":
                P("M12,12 m-7,0 a7,7 0 1,0 14,0 a7,7 0 1,0 -14,0", null, F("#FF4FC3F7"), 1.4);
                P("M12,12 L19,12 A7,7 0 0,0 12,5 Z M12,12 L5,12 A7,7 0 0,0 12,19 Z", F("#FF4FC3F7"), null, 0);
                P("M2,12 L22,12 M12,2 L12,22", null, F("#FF4FC3F7"), 1.0);
                return true;
            case "ArchZoomCenter":
                P("M10,10 m-6,0 a6,6 0 1,0 12,0 a6,6 0 1,0 -12,0", null, Ink, 1.4);
                P("M14.5,14.5 L21,21", null, Ink, 2.2);
                AddDot(new Point(10, 10), F("#FF4FC3F7"), 2.2);
                return true;
            case "ArchPipeCold":
                P("M3,17 L12,17 Q16,17 16,13 L16,4", null, F("#FF2E86DE"), 3.2);
                P("M2,15 L2,19 M15,3 L18,3", null, Ink, 1.2);
                return true;
            case "ArchPipeHot":
                P("M3,17 L12,17 Q16,17 16,13 L16,4", null, F("#FFE74C3C"), 3.2);
                P("M2,15 L2,19 M15,3 L18,3", null, Ink, 1.2);
                return true;
            case "ArchPipeWaste":
                P("M3,17 L12,17 Q16,17 16,13 L16,4", null, F("#FFEDEDE8"), 3.2);
                P("M2,15 L2,19 M15,3 L18,3", null, Ink, 1.2);
                return true;
            case "ArchPipeVent":
                P("M3,17 L12,17 Q16,17 16,13 L16,4", null, F("#FF9AA3A8"), 3.2);
                P("M2,15 L2,19 M15,3 L18,3", null, Ink, 1.2);
                return true;
            case "ArchPipeGas":
                P("M3,17 L12,17 Q16,17 16,13 L16,4", null, F("#FFF1C40F"), 3.2);
                P("M2,15 L2,19 M15,3 L18,3", null, Ink, 1.2);
                return true;
            case "ArchDuctSupply": case "ArchDuctReturn":
                P("M3,9 L15,9 L15,3 L21,3 L21,21 L3,21 Z", PaperFil, Ink, 1.2);
                P("M6,15 L12,15", null, F(Kind == "ArchDuctSupply" ? "#FF3498DB" : "#FF9B59B6"), 2.4);
                return true;
            case "ArchWaterHeater":
                P("M7,4 L17,4 L17,20 L7,20 Z", PaperFil, Ink, 1.3);
                P("M10,4 L10,1 M14,4 L14,1", null, F("#FFE74C3C"), 1.6);
                P("M10,16 Q12,12 14,16", null, F("#FFE67E22"), 1.4);
                return true;
            case "ArchFurnace": case "ArchCondenser":
                P("M5,4 L19,4 L19,20 L5,20 Z", PaperFil, Ink, 1.3);
                P(Kind == "ArchFurnace" ? "M8,8 L16,8 M8,11 L16,11 M8,14 L16,14" : "M12,12 m-5,0 a5,5 0 1,0 10,0 a5,5 0 1,0 -10,0", null, EdgeDeep, 1.0);
                return true;
            case "ArchDiffuser": case "ArchReturnGrille": case "ArchExhaustFan":
                P("M4,4 L20,4 L20,20 L4,20 Z", PaperFil, Ink, 1.2);
                P(Kind == "ArchDiffuser" ? "M7,7 L17,17 M17,7 L7,17" : "M7,8 L17,8 M7,12 L17,12 M7,16 L17,16", null, Accent, 1.0);
                return true;
            case "ArchFloorDrain": case "ArchCleanout":
                P("M12,12 m-7,0 a7,7 0 1,0 14,0 a7,7 0 1,0 -14,0", PaperFil, Ink, 1.3);
                P(Kind == "ArchFloorDrain" ? "M8,10 L16,10 M8,12 L16,12 M8,14 L16,14" : "M12,8 L12,16 M8,12 L16,12", null, EdgeDeep, 1.0);
                return true;
            case "ArchHoseBibb":
                P("M3,10 L12,10 L12,18", null, Ink, 2.2);
                P("M9,6 L15,6 M12,6 L12,10", null, Accent, 1.6);
                return true;
            case "ArchReceptacle": case "ArchGfci":
                P("M6,3 L18,3 L18,21 L6,21 Z", PaperFil, Ink, 1.2);
                P("M10,7 L10,10 M14,7 L14,10 M10,14 L10,17 M14,14 L14,17", null, Ink, 1.4);
                if (Kind == "ArchGfci") P("M9,11.5 L15,11.5", null, F("#FFC0392B"), 1.6);
                return true;
            case "ArchSwitch":
                P("M6,3 L18,3 L18,21 L6,21 Z", PaperFil, Ink, 1.2);
                P("M11,8 L13,8 L13,16 L11,16 Z", Accent, null, 0);
                return true;
            case "ArchPanel":
                P("M5,2 L19,2 L19,22 L5,22 Z", PaperFil, Ink, 1.3);
                P("M8,6 L16,6 M8,9 L16,9 M8,12 L16,12 M8,15 L16,15 M8,18 L16,18", null, EdgeDeep, 0.9);
                return true;
            case "ArchHvacLoads":
                // a house with a warm and a cool arrow
                P("M3,12 L12,4 L21,12 L21,21 L3,21 Z", PaperFil, Ink, 1.2);
                P("M8,18 L8,11 M6.3,12.8 L8,11 L9.7,12.8", null, F("#FFE74C3C"), 1.6);
                P("M16,11 L16,18 M14.3,16.2 L16,18 L17.7,16.2", null, F("#FF2E86DE"), 1.6);
                return true;
            case "ArchDesignConditions":
                P("M10,3.5 A2,2 0 0 1 14,3.5 L14,14.5 A4,4 0 1 1 10,14.5 Z", PaperFil, Ink, 1.1);
                AddDot(new Point(12, 18), F("#FFE74C3C"), 2.6);
                P("M12,8 L12,17", null, F("#FFE74C3C"), 1.6);
                P("M16,6 L19,6 M16,9 L18,9 M16,12 L19,12", null, Dim, 0.9);
                return true;
            case "ArchSetAirflow":
                P("M4,5 L20,5 L20,8 L4,8 Z", F("#FFB7BCC0"), EdgeDeep, 1.0);
                P("M7,10 L5,19 M12,10 L12,20 M17,10 L19,19", null, F("#FF3498DB"), 1.5);
                P("M3.8,17.2 L5,19 L6.6,17.6 M10.5,18.4 L12,20 L13.5,18.4 M17.4,17.6 L19,19 L20.2,17.2", null, F("#FF3498DB"), 1.2);
                return true;
            case "ArchMepSize":
                // a pipe with a dimension across it
                P("M3,9 L17,9 L17,17 L3,17 Z", F("#FFB87333"), EdgeDeep, 1.0);
                P("M20.5,6 L20.5,20 M18.5,9 L22.5,9 M18.5,17 L22.5,17", null, Ink, 1.1);
                P("M20.5,6 L19.3,8 M20.5,6 L21.7,8 M20.5,20 L19.3,18 M20.5,20 L21.7,18", null, Ink, 1.0);
                return true;
            case "ArchResize":
                P("M2,10 L9,10 L9,14 L2,14 Z", F("#FF8A9096"), EdgeDeep, 0.9);
                P("M13,7 L22,7 L22,17 L13,17 Z", F("#FFB87333"), EdgeDeep, 1.0);
                P("M9.5,12 L12.5,12 M11,10.5 L12.5,12 L11,13.5", null, Accent, 1.3);
                return true;
            case "ArchAutoCircuit":
                P("M3,3 L12,3 L12,21 L3,21 Z", PaperFil, Ink, 1.1);
                P("M5.5,7 L9.5,7 M5.5,11 L9.5,11 M5.5,15 L9.5,15", null, EdgeDeep, 0.9);
                P("M12,7 Q17,7 18,11 M12,11 L20,11 M12,15 Q17,15 18,19", null, F("#FFE8C547"), 1.6);
                AddDot(new Point(18.5, 11), Accent, 1.8); AddDot(new Point(18, 19), Accent, 1.8);
                return true;
            case "ArchPanelSchedule":
                P("M3.5,3 L20.5,3 L20.5,21 L3.5,21 Z", PaperFil, EdgeDeep, 1.1);
                P("M12,3 L12,21", null, Ink, 1.3);
                P("M3.5,7 L20.5,7 M3.5,10.5 L20.5,10.5 M3.5,14 L20.5,14 M3.5,17.5 L20.5,17.5", null, Dim, 0.8);
                P("M10.2,8.8 L13.8,8.8 M10.2,15.8 L13.8,15.8", null, F("#FFE67E22"), 1.4);
                return true;
            case "ArchCable": case "ArchConduit":
                P("M3,18 Q8,4 13,12 T21,6", null, F(Kind == "ArchCable" ? "#FFE8C547" : "#FFA9AEB2"), Kind == "ArchCable" ? 2.0 : 3.0);
                return true;
            case "ArchMepConnections":
                P("M3,12 L10,12 M14,12 L21,12 M12,3 L12,10", null, Ink, 2.4);
                AddDot(new Point(12, 12), Accent, 3);
                return true;
            case "ArchMepCheck":
                P("M3,8 L21,8", null, F("#FF2E86DE"), 2.4);
                P("M8,3 L8,21", null, F("#FFE74C3C"), 2.4);
                P("M14,14 L20,20 M20,14 L14,20", null, Accent, 1.8);
                return true;
            case "ArchVideo":
                P("M2,6 L16,6 L16,18 L2,18 Z", PaperFil, Ink, 1.3);
                P("M16,10 L22,6 L22,18 L16,14 Z", Accent, null, 0);
                return true;
            case "ArchBuildVideo":
                P("M3,20 L21,20", null, Ink, 1.4);
                P("M5,20 L5,12 L12,6 L19,12 L19,20", null, EdgeDeep, 1.2);
                P("M8,20 L8,14 M12,20 L12,10 M16,20 L16,14", null, Accent, 1.4);
                return true;
            case "ArchGutter":
                P("M3,8 L15,3 L21,8", null, Ink, 1.4);
                P("M4,9 L4,12 Q4,14 6,14 L18,14 Q20,14 20,12 L20,9", null, Accent, 1.6);
                P("M17,14 L17,21", null, Accent, 2.2);
                return true;
            case "ArchRainBarrel":
                P("M7,6 L17,6 L17,19 L7,19 Z", PaperFil, Ink, 1.4);
                P("M7,10 L17,10 M7,15 L17,15", null, EdgeDeep, 0.7);
                P("M12,2 L12,6", null, Accent, 2.0);
                P("M17,17 L20,17", null, Ink, 1.2);
                return true;
            case "ArchCistern":
                P("M4,8 Q12,3 20,8 L20,20 L4,20 Z", PaperFil, Ink, 1.4);
                P("M4,14 L20,14", null, Accent, 1.2);
                P("M12,1 L12,6", null, Accent, 2.0);
                return true;
            case "ArchRainGarden":
                P("M2,10 L6,14 L18,14 L22,10", null, Ink, 1.4);
                P("M6,13 L18,13", null, Accent, 1.4);
                P("M9,13 L8,8 M12,13 L12,7 M15,13 L16,8", null, F("#FF6DBE6A"), 1.4);
                return true;
            case "ArchDetails":
                P("M3,3 L21,3 L21,21 L3,21 Z", PaperFil, EdgeDeep, 1.0);
                P("M6,6 L10,6 L10,18 L6,18 Z", null, Ink, 1.2);
                P("M6,6 L10,18 M10,6 L6,18", null, Ink, 0.6);
                P("M10,10 L18,10 M10,14 L18,14", null, Accent, 1.2);
                AddDot(new Point(10, 10), Accent, 1); AddDot(new Point(10, 14), Accent, 1);
                return true;
            case "ArchWallDetail":
                P("M4,3 L4,21 M8,3 L8,21 M11,3 L11,21", null, Ink, 1.2);
                P("M8,5 L11,8 M8,9 L11,12 M8,13 L11,16 M8,17 L11,20", null, EdgeDeep, 0.7);
                P("M11,7 L20,7 M11,13 L20,13", null, Accent, 1.2);
                return true;
            case "ArchBidSchedule":
                P("M4,3 L20,3 L20,21 L4,21 Z", PaperFil, EdgeDeep, 1.0);
                P("M4,7 L20,7 M4,11 L20,11 M4,15 L20,15 M11,3 L11,21", null, EdgeDeep, 0.7);
                P("M13,18.5 L18,18.5", null, Accent, 1.8);
                P("M15.5,16 L15.5,21", null, Accent, 1.8);
                return true;
            case "ArchSheetDesigner":
                P("M3,4 L21,4 L21,20 L3,20 Z", PaperFil, EdgeDeep, 1.0);
                P("M16,4 L16,20 M16,9 L21,9 M16,13 L21,13 M16,17 L21,17", null, Ink, 0.9);
                P("M5,17 L12,10 L14,12 L7,19 L5,19 Z", Accent, null, 0);
                return true;
            case "ArchSheetTemplate":
                P("M3,4 L21,4 L21,20 L3,20 Z", PaperFil, EdgeDeep, 1.4);
                P("M16,4 L16,20 M16,8 L21,8 M16,12 L21,12 M16,16 L21,16", null, Ink, 1.0);
                return true;
            case "ArchSheetFields":
                P("M4,4 L20,4 L20,20 L4,20 Z", PaperFil, EdgeDeep, 1.0);
                P("M4,9 L20,9 M4,14 L20,14", null, EdgeDeep, 0.8);
                P("M6,7 L12,7 M6,12 L15,12 M6,17 L10,17", null, Accent, 1.4);
                return true;
            case "ArchRevisions":
                P("M12,3 L21,19 L3,19 Z", null, Ink, 1.4);
                P("M12,9 L12,14", null, Accent, 1.8);
                AddDot(new Point(12, 16.5), Accent, 1);
                return true;
            case "ArchScaleBar":
                P("M3,10 L7.5,10 L7.5,14 L3,14 Z M12,10 L16.5,10 L16.5,14 L12,14 Z", Ink, Ink, 0.8);
                P("M7.5,10 L12,10 L12,14 L7.5,14 Z M16.5,10 L21,10 L21,14 L16.5,14 Z", PaperFil, Ink, 0.8);
                return true;
            case "ArchPlot":
                P("M6,3 L18,3 L18,9 L6,9 Z", PaperFil, EdgeDeep, 1.0);
                P("M3,9 L21,9 L21,17 L3,17 Z", F("#FF8A9096"), EdgeDeep, 1.0);
                P("M6,14 L18,14 L18,21 L6,21 Z", PaperFil, EdgeDeep, 1.0);
                return true;
            case "ArchHelp":
                AddDot(new Point(12, 12), AccentSoft, 9.5);
                P("M12,3 A9,9 0 1 1 11.99,3 Z", null, Accent, 1.4);
                P("M9.2,9.6 C9.2,6.2 14.8,6.2 14.8,9.6 C14.8,11.6 12,11.8 12,14.2", null, Accent, 1.8);
                AddDot(new Point(12, 17.4), Accent, 1.3);
                return true;
            case "ArchNews":
                P("M4,4 L17,4 L17,20 L6,20 A2,2 0 0 1 4,18 Z", PaperFil, EdgeDeep, 1.1);
                P("M17,8 L20,8 L20,18 A2,2 0 0 1 18,20 L17,20", null, EdgeDeep, 1.1);
                P("M7,7.5 L14,7.5 L14,11 L7,11 Z", AccentSoft, Accent, 0.9);
                P("M7,14 L14,14 M7,16.8 L12,16.8", null, Ink, 1.0);
                return true;
            case "ArchSuggest":
                P("M12,3 C7.5,3 5.5,6.5 5.5,9.5 C5.5,12.5 8,13.8 8.6,16 L15.4,16 C16,13.8 18.5,12.5 18.5,9.5 C18.5,6.5 16.5,3 12,3 Z", Gold, F("#FFB5964E"), 1.1);
                P("M9,18 L15,18 M9.8,20.5 L14.2,20.5", null, EdgeDeep, 1.4);
                P("M12,6.5 L12,11 M10,9 L14,9", null, White, 1.4);
                return true;
            case "ArchProblem":
                P("M12,3 L21.5,20 L2.5,20 Z", F("#FFF0A020"), F("#FFB0700A"), 1.2);
                P("M12,9 L12,14.5", null, Ink, 2);
                AddDot(new Point(12, 17.2), Ink, 1.2);
                return true;
            case "ArchUpdate":
                P("M12,3 A9,9 0 1 1 11.99,3 Z", F("#FF1F5E43"), Green, 1.3);
                P("M12,6.5 L12,15 M8,11.5 L12,15.5 L16,11.5", null, White, 1.8);
                P("M7.5,18 L16.5,18", null, White, 1.6);
                return true;
            case "ArchLicence":
                AddDot(new Point(8, 12), Gold, 4.6);
                AddDot(new Point(8, 12), PaperFil, 1.6);
                P("M12,11 L21,11 L21,13 L19.5,13 L19.5,15.5 L17.5,15.5 L17.5,13 L12,13 Z", Gold, F("#FFB5964E"), 0.9);
                return true;
            case "ArchAbout":
                AddDot(new Point(12, 12), AccentSoft, 9.5);
                P("M12,3 A9,9 0 1 1 11.99,3 Z", null, Accent, 1.4);
                AddDot(new Point(12, 7.6), Accent, 1.3);
                P("M12,10.5 L12,17", null, Accent, 2);
                return true;
            case "ArchWallBuilder":
                // layers side by side: cladding, membrane, studs with batts, drywall
                P("M3,4 L6,4 L6,20 L3,20 Z", F("#FFECE9E1"), Wall, 0.9);
                P("M6.8,4 L7.8,4 L7.8,20 L6.8,20 Z", F("#FF2F3A44"), F("#FF2F3A44"), 0.6);
                P("M8.5,4 L15.5,4 L15.5,20 L8.5,20 Z", F("#FFF2D6C9"), Wood, 0.9);
                P("M9,7 L15,9 L9,11 L15,13 L9,15 L15,17", null, F("#FFB06A50"), 0.8);
                P("M16.2,4 L18,4 L18,20 L16.2,20 Z", PaperFil, EdgeDeep, 0.9);
                P("M19.5,3 L21.5,3 M20.5,3 L20.5,21 M19.5,21 L21.5,21", null, Accent, 1.1);
                return true;
            case "ArchWallSection":
                P("M8,3 L14,3 L14,15 L8,15 Z", F("#FFF2D6C9"), Wall, 1.0);
                P("M8,15 L14,15 L14,16.5 L8,16.5 Z", WoodFil, Wood, 0.8);
                P("M8,16.5 L21,16.5 L21,19 L8,19 Z", F("#FFA7A49D"), EdgeDeep, 1.0);
                P("M8,19 L13,19 L13,22 L8,22 Z", F("#FFA7A49D"), EdgeDeep, 1.0);
                P("M2.5,20 L8,20", null, F("#FF5A4A30"), 1.4);
                P("M15.5,6 L20.5,6 M15.5,9 L20.5,9 M15.5,12 L19,12", null, Ink, 1.0);
                return true;
            case "ArchFramingList":
                P("M4,3.5 L16,3.5 L20,7.5 L20,20.5 L4,20.5 Z", PaperFil, EdgeDeep, 1.1);
                P("M7,9 L17,9 M7,12.5 L17,12.5 M7,16 L14,16", null, Ink, 1.1);
                P("M6,18.5 L9,18.5 L9,19.5 L6,19.5 Z", WoodFil, Wood, 0.6);
                return true;
            case "ArchClash":
                P("M9,3 L15,3 L15,21 L9,21 Z", WallFil, Wall, 1.1);
                P("M2,10 L22,10 L22,14 L2,14 Z", F("#FF4C8DF0"), F("#FF9CC4FF"), 1.0);
                P("M12,8.2 L13.2,10.6 L15.8,10.2 L14,12 L15.8,13.8 L13.2,13.4 L12,15.8 L10.8,13.4 L8.2,13.8 L10,12 L8.2,10.2 L10.8,10.6 Z", F("#FFE5484D"), F("#FFFFD1D1"), 0.7);
                return true;
            case "ArchClashList":
                P("M4,3.5 L16,3.5 L20,7.5 L20,20.5 L4,20.5 Z", PaperFil, EdgeDeep, 1.1);
                AddDot(new Point(8, 9.5), F("#FFE5484D"), 2.2); AddDot(new Point(8, 13.5), F("#FFF0A020"), 2.2); AddDot(new Point(8, 17.5), Green, 2.2);
                P("M11,9.5 L17,9.5 M11,13.5 L17,13.5 M11,17.5 L15,17.5", null, Ink, 1.1);
                return true;
            case "ArchStair":
                P("M3,21 L3,17 L7.5,17 L7.5,13 L12,13 L12,9 L16.5,9 L16.5,5 L21,5 L21,21 Z", WallFil, Wall, 1.2);
                P("M3,17 L7.5,17 M7.5,13 L12,13 M12,9 L16.5,9 M16.5,5 L21,5", null, Gold, 1.4);
                return true;
            case "ArchRoom":
                P("M3.5,3.5 L20.5,3.5 L20.5,20.5 L3.5,20.5 Z", AccentSoft, Accent, 1.4);
                P("M8,10 L16,10 M8,13.5 L14,13.5", null, Ink, 1.3);
                return true;
            case "ArchGrid":
                P("M7,4 L7,20 M17,4 L17,20 M4,9 L20,9 M4,16 L20,16", null, Dim, 1);
                AddDot(new Point(7, 3), Accent, 4); AddDot(new Point(17, 3), Accent, 4);
                return true;
            case "ArchLevel":
                P("M3,8 L17,8 M3,16 L17,16", null, Ink, 1.3);
                P("M17,8 L20,5 L20,11 Z M17,16 L20,13 L20,19 Z", GoldFil, GoldDeep, 1);
                return true;
            case "ArchComponent":
                DrawIso("IsoSE");
                AddDot(new Point(18.5, 18.5), Green, 5);
                P("M18.5,16.5 L18.5,20.5 M16.5,18.5 L20.5,18.5", null, White, 1.2);
                return true;
            case "ArchCabinet":
                P("M3,9 L21,9 L21,20 L3,20 Z", WoodFil, Wood, 1.2);
                P("M2,7 L22,7 L22,9 L2,9 Z", PaperFil, EdgeDeep, 1);
                P("M12,9 L12,20 M3,12.5 L21,12.5", null, Wood, 1);
                P("M10.3,15 L10.3,17.5 M13.7,15 L13.7,17.5 M10.5,10.8 L13.5,10.8", null, Gold, 1.3);
                return true;
            case "ArchFurniture":
                P("M4,12 L20,12 L20,16 L4,16 Z", WoodFil, Wood, 1.2);
                P("M5,7 L19,7 L19,12 L5,12 Z", G("#D99A6C", "#A86940"), Wood, 1.1);
                P("M5,16 L5,20 M19,16 L19,20", null, Wood, 1.6);
                return true;
            case "ArchFurnitureCreator":
                P("M3,13 L15,13 L15,16 L3,16 Z", WoodFil, Wood, 1.2);
                P("M4.5,16 L4.5,21 M13.5,16 L13.5,21", null, Wood, 1.6);
                P("M14,9.5 L19.5,4 L21.5,6 L16,11.5 L13.5,12 Z", GoldFil, GoldDeep, 1);
                return true;
            case "ArchLight":
                P("M12,2.5 L12,7", null, Dim, 1.2);
                P("M6,13 C6,8.5 18,8.5 18,13 Z", GoldFil, GoldDeep, 1.2);
                P("M7,16 L5,19 M12,16.5 L12,20 M17,16 L19,19", null, Gold, 1.4);
                return true;
            case "ArchPlumbing":
                P("M5,10 L19,10 C19,16 16,19 12,19 C8,19 5,16 5,10 Z", IceFil, Ice, 1.2);
                P("M12,4 L12,8 M9,4 L15,4", null, EdgeDeep, 1.6);
                return true;
            case "ArchRender":
                P("M3,5 L21,5 L21,19 L3,19 Z", Glass, Edge, 1.3);
                P("M3,16 L9,10 L13,14 L16,11 L21,16 L21,19 L3,19 Z", RedFil, Red, 1);
                AddDot(new Point(16.5, 8.5), Gold, 3.4);
                return true;
            case "ArchSun":
                AddDot(new Point(12, 12), Gold, 8);
                P("M12,2 L12,5 M12,19 L12,22 M2,12 L5,12 M19,12 L22,12 M5,5 L7,7 M17,17 L19,19 M19,5 L17,7 M5,19 L7,17", null, GoldDeep, 1.4);
                return true;
            case "ArchCivilLink":
                P("M2,18 C6,14 10,17 14,13 C17,10 20,12 22,10 L22,21 L2,21 Z", TealFil, Teal, 1.1);
                P("M8,4 L16,4 L16,10 L8,10 Z", WallFil, Wall, 1);
                P("M12,10 L12,14", null, Gold, 1.6);
                return true;
            case "ArchPublish":
                P("M2,18 C6,14 10,17 14,13 C17,10 20,12 22,10 L22,21 L2,21 Z", TealFil, Teal, 1.1);
                P("M12,14 L12,3 M8.5,6.5 L12,3 L15.5,6.5", null, Green, 1.8);
                return true;
            case "ArchOpeningCreator":
                P("M4,3.5 L15,3.5 L15,20.5 L4,20.5 Z", IceFil, Ice, 1.4);
                P("M9.5,3.5 L9.5,20.5 M4,12 L15,12", null, White, 1.1);
                P("M13.5,19.5 L19.5,9 L22,10.5 L16,21 L13,21.5 Z", WoodFil, Wood, 1);
                P("M19.5,9 L20.5,7.3 L23,8.8 L22,10.5", GoldFil, GoldDeep, 0.9);
                return true;
            case "ArchCapture":
                for (int i = 0; i < 16; i++) AddDot(new Point(3.5 + (i * 7) % 17, 3.5 + (i * 5) % 17), Violet, 1.2);
                P("M8,6.5 L16,6.5 L16,17.5 L8,17.5 Z", IceFil, Ice, 1.3);
                P("M2.5,7 L2.5,2.5 L7,2.5 M17,21.5 L21.5,21.5 L21.5,17", null, Green, 1.8);
                return true;
            case "ArchFitWall":
                for (int i = 0; i < 14; i++) AddDot(new Point(4 + (i * 7) % 16, 5 + (i * 5) % 14), Violet, 1.4);
                P("M4,19 L20,19 L20,21 L4,21 Z", WallFil, Wall, 1);
                P("M4,12 L20,12", null, Gold, 1.4);
                return true;
            case "ArchSchedule":
                P("M4,3.5 L20,3.5 L20,20.5 L4,20.5 Z", PaperFil, EdgeDeep, 1.1);
                P("M4,8 L20,8 M4,12 L20,12 M4,16 L20,16 M10,3.5 L10,20.5", null, Dim, 0.9);
                return true;
            case "ArchCutList":
                P("M3,6 L21,6 L21,18 L3,18 Z", WoodFil, Wood, 1.1);
                P("M9,6 L9,18 M15,6 L15,12 M9,12 L21,12", null, Red, 1.1);
                return true;
            case "ArchSheet":
                // landscape sheet with a plan on it and the title block strip
                P("M2.5,5 L21.5,5 L21.5,19 L2.5,19 Z", PaperFil, EdgeDeep, 1.1);
                P("M2.5,16 L21.5,16 M16,16 L16,19", null, EdgeDeep, 0.9);
                P("M5,7.5 L13,7.5 L13,13.5 L5,13.5 Z M9,7.5 L9,11", null, Wall, 1.2);
                P("M15,8 L19.5,8 M15,10 L19.5,10 M15,12 L18,12", null, Dim, 0.9);
                return true;
            case "ArchSheetSet":
                P("M6,3 L22,3 L22,15 L6,15 Z", PaperFil, EdgeDeep, 1.0);
                P("M4,5.5 L20,5.5 L20,17.5 L4,17.5 Z", PaperFil, EdgeDeep, 1.0);
                P("M2,8 L18,8 L18,20 L2,20 Z", PaperFil, EdgeDeep, 1.1);
                P("M2,17.5 L18,17.5", null, EdgeDeep, 0.9);
                P("M5,10.5 L11,10.5 L11,15 L5,15 Z", null, Wall, 1.1);
                return true;
            case "ArchPlaceView":
                P("M2.5,5 L21.5,5 L21.5,19 L2.5,19 Z", PaperFil, EdgeDeep, 1.1);
                P("M5,8 L12,8 L12,14 L5,14 Z", null, Wall, 1.2);
                P("M14,13 L19,13 L19,17 L14,17 Z", null, Accent, 1.2);
                P("M18,4 L18,10 M15,7 L21,7", null, AccentDeep, 1.5);
                return true;
            case "ArchPdf":
                P("M4,3.5 L15,3.5 L20,8.5 L20,20.5 L4,20.5 Z", PaperFil, EdgeDeep, 1.1);
                P("M15,3.5 L15,8.5 L20,8.5", null, EdgeDeep, 0.9);
                P("M6.5,17 L6.5,12 L8.5,12 a1.3,1.3 0 0 1 0,2.6 L6.5,14.6 M10.5,12 L10.5,17 L11.6,17 a2.5,2.5 0 0 0 0,-5 Z M15.5,17 L15.5,12 L18,12 M15.5,14.5 L17.5,14.5", null, Red, 1.1);
                return true;
            // ---- annotation: a wall piece with ice-blue dimension work
            case "ArchDim":
                P("M3,15 L21,15 L21,20 L3,20 Z", WallFil, Wall, 1.2);
                P("M4,13 L4,5 M20,13 L20,5", null, EdgeDeep, 0.9);
                P("M2.5,8 L21.5,8", null, Accent, 1.3);
                P("M2.8,9.8 L5.2,6.2 M18.8,9.8 L21.2,6.2", null, AccentDeep, 1.6);
                P("M9,5.5 L15,5.5", null, Accent, 1.0);
                return true;
            case "ArchDimAligned":
                P("M4,21 L9,21 L20,10 L15,10 Z", WallFil, Wall, 1.2);
                P("M2.5,15 L12.5,5 M7.5,20 L17.5,10", null, EdgeDeep, 0.8);
                P("M4.5,12 L14,2.5", null, Accent, 1.3);
                P("M4.4,14.2 L6.2,9.8 M13.6,4.8 L15.6,0.8", null, AccentDeep, 1.4);
                return true;
            case "ArchText":
                P("M4,5 L16,5 M10,5 L10,19 M7.5,19 L12.5,19", null, Accent, 2.0);
                P("M15,11 L21,11 M15,15 L21,15 M15,19 L19,19", null, EdgeDeep, 1.1);
                return true;
            case "ArchLeader":
                P("M11,6 L21,6 M11,10 L19,10", null, EdgeDeep, 1.2);
                P("M10,7 L8,7 L4,18", null, Accent, 1.3);
                P("M3,21 L3.2,16.2 L6,17.4 Z", AccentDeep, AccentDeep, 1.0);
                return true;
            case "ArchTag":
                P("M3,14 L13,14 L13,21 L3,21 Z", WallFil, Wall, 1.1);
                P("M12,3 L21,3 L21,9 L12,9 Z", PaperFil, Accent, 1.3);
                P("M14,6 L19,6", null, AccentDeep, 1.2);
                P("M12.5,9 L9,15", null, Accent, 1.1);
                return true;
            case "ArchElevation":
                P("M3,11 L12,4 L21,11", null, EdgeDeep, 1.3);
                P("M5,10 L19,10 L19,20 L5,20 Z", PaperFil, Wall, 1.2);
                P("M8,13 L11,13 L11,16 L8,16 Z M14,13 L16.5,13 L16.5,20 L14,20 Z", null, Accent, 1.1);
                P("M2,20.5 L22,20.5", null, EdgeDeep, 1.8);
                return true;
            case "ArchSection":
                P("M3,11 L12,4 L21,11", null, EdgeDeep, 1.3);
                P("M5,10 L6.5,10 L6.5,20 L5,20 Z M17.5,10 L19,10 L19,20 L17.5,20 Z M5,14 L19,14 L19,15.2 L5,15.2 Z", WallFil, Wall, 1.0);
                P("M2,20.5 L22,20.5", null, EdgeDeep, 1.8);
                P("M12,2 L12,6 M12,8 L12,12", null, AccentDeep, 1.2);
                return true;
            case "ArchIfc":
                P("M4,3.5 L15,3.5 L20,8.5 L20,20.5 L4,20.5 Z", PaperFil, EdgeDeep, 1.1);
                P("M7,16 L7,11 M9.5,16 L9.5,11 L12,11 M9.5,13.5 L11.5,13.5 M16.5,11 L14,11 L14,16 L16.5,16", null, Accent, 1.3);
                return true;
            default:
                return false;
        }
    }
}
