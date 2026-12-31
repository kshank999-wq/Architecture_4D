using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Architecture4D.App.Icons;

// Copied from Civil Survey 4D (src/VXCivilSurvey.App/Icons/VxIcon.xaml.cs) so both programs share one
// look; the civil-only design-line badges were removed. To be moved into a shared UI library
// (docs/ARCHITECTURE.md, "Shared kernel") rather than maintained twice.

/// <summary>
/// Custom vector icon library for VX toolbars. Each icon is hand-drawn geometry
/// that depicts its function (no icon fonts). Set <see cref="Kind"/> to pick one.
/// Grows as new toolbars are built.
/// </summary>
public partial class VxIcon : UserControl
{
    public static readonly DependencyProperty KindProperty =
        DependencyProperty.Register(nameof(Kind), typeof(string), typeof(VxIcon),
            new PropertyMetadata("Top", (d, _) => ((VxIcon)d).Build()));

    public string Kind
    {
        get => (string)GetValue(KindProperty);
        set => SetValue(KindProperty, value);
    }

    public VxIcon()
    {
        InitializeComponent();
        Build();
    }

    // ---- palette ----
    private static SolidColorBrush F(string hex)
    {
        var b = (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;
        b.Freeze();
        return b;
    }
    /// <summary>Vertical gradient — gives every filled shape a bit of depth.</summary>
    private static LinearGradientBrush G(string top, string bottom, double angleDeg = 90)
    {
        double r = angleDeg * Math.PI / 180;
        var b = new LinearGradientBrush
        {
            StartPoint = new Point(0.5 - Math.Cos(r) / 2, 0.5 - Math.Sin(r) / 2),
            EndPoint = new Point(0.5 + Math.Cos(r) / 2, 0.5 + Math.Sin(r) / 2)
        };
        b.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString(top)!, 0));
        b.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString(bottom)!, 1));
        b.Freeze();
        return b;
    }

    // ================= VX icon palette =================
    // Each function family owns a hue; fills are gradients, strokes are the deeper end
    // of the same hue. Keeps the set colourful but coherent.

    // Blue — drawing / primary geometry
    private static readonly Brush Accent    = F("#3E8EF7");   // stroke
    private static readonly Brush AccentDeep= F("#2563C9");
    private static readonly Brush AccentFil = G("#7FBBFF", "#3D7FE0");
    private static readonly Brush AccentSoft= F("#553B82F6");

    // Amber — highlights, plotting, "on" states
    private static readonly Brush Gold      = F("#F5B840");
    private static readonly Brush GoldDeep  = F("#D2911F");
    private static readonly Brush GoldFil   = G("#FFD877", "#EDA92F");

    // Teal — survey / measurement
    private static readonly Brush Teal      = F("#3FC5B7");
    private static readonly Brush TealFil   = G("#7FE3D9", "#2AA79A");

    // Green — create / add / confirm
    private static readonly Brush Green     = F("#4CBF6A");
    private static readonly Brush GreenFil  = G("#88E0A0", "#37A455");

    // Coral — delete / close / stop
    private static readonly Brush Red       = F("#E8604E");
    private static readonly Brush RedFil    = G("#FF9184", "#D24736");

    // Violet — point cloud / 3D
    private static readonly Brush Violet    = F("#A87BF0");
    private static readonly Brush VioletFil = G("#C9A6FF", "#8355D6");

    // Ice — frozen / inactive-cold states
    private static readonly Brush Ice       = F("#7FC4FF");
    private static readonly Brush IceFil    = G("#B3DCFF", "#5FA8EE");

    // Neutrals — line work, paper, disabled
    private static readonly Brush Edge      = F("#D4DCE6");
    private static readonly Brush EdgeDeep  = F("#9AA7B6");
    private static readonly Brush Ink       = F("#D4DCE6");
    private static readonly Brush Dim       = F("#767D87");
    private static readonly Brush White     = F("#FFFFFF");
    private static readonly Brush Glass     = G("#3AFFFFFF", "#14FFFFFF");
    private static readonly Brush PaperFil  = G("#FAF8F2", "#E3DFD3");

    // Locks
    private static readonly Brush LockGray  = F("#B4BDC8");
    private static readonly Brush LockGold  = F("#F09A55");

    // Isometric cube shading
    private static readonly Brush IsoTop    = G("#8CC5FF", "#6FB0FA");
    private static readonly Brush IsoLeft   = G("#2E5C9B", "#22467A");
    private static readonly Brush IsoRight  = G("#5A93E0", "#3F72BC");

    // Stacked plates (layer icons)
    private static readonly Brush PlateDk   = G("#4A525C", "#343A43");
    private static readonly Brush PlateMd   = G("#616A76", "#464E58");
    private static readonly Brush Chevron   = F("#B4BDC8");

    // ---- isometric cube vertices (24x24) ----
    private static readonly Point V0 = new(12, 3.0), V1 = new(20.5, 8.0), V2 = new(20.5, 16.0),
                                  V3 = new(12, 21.0), V4 = new(3.5, 16.0), V5 = new(3.5, 8.0), Cc = new(12, 12.0);
    private static Point[] TopFace   => new[] { V5, V0, V1, Cc };
    private static Point[] RightFace => new[] { V1, V2, V3, Cc };
    private static Point[] LeftFace  => new[] { V3, V4, V5, Cc };

    private void Build()
    {
        if (Root == null) return;
        Root.Children.Clear();
        // A malformed icon must never bring the window down — draw nothing instead.
        try { BuildCore(); } catch { Root.Children.Clear(); }
    }

    private void BuildCore()
    {
        // Architectural icons (Icons/ArchIcons.cs) come first; everything else is Civil Survey 4D's set.
        if (BuildArchitectural()) return;

        switch (Kind)
        {
            case "Camera": DrawCamera(); break;
            case "IsoSW": case "IsoSE": case "IsoNE": case "IsoNW": DrawIso(Kind); break;
            case "Top": case "Bottom": case "Left": case "Right": case "Front": case "Back": DrawOrtho(Kind); break;

            case "LayerManager": DrawLayers(Accent, ""); break;
            case "NewLayer":     DrawLayers(PlateMd, "plus"); break;
            case "DeleteLayer":  DrawLayers(PlateMd, "x"); break;
            case "SetCurrent":   DrawLayers(PlateMd, "check"); break;
            case "Berm":             DrawBerm(); break;
            case "GradingRules":     DrawGradingRules(); break;
            case "RetainingWall":    DrawRetainingWall(); break;
            case "ConstructionNote": DrawConstructionNote(); break;
            case "NoteLegend":       DrawNoteLegend(); break;
            case "Regrade":          DrawRegrade(); break;
            case "ZoomFail":         DrawZoomFail(); break;
            case "NewLayerGroup":    DrawLayerGroup("plus"); break;
            case "DeleteLayerGroup": DrawLayerGroup("x"); break;
            case "LayerState":       DrawLayerState(); break;

            // Tables and legends. A table is ruled; a legend is a key, so it is drawn as one.
            case "TablePlace":       DrawTablePlace(); break;
            case "TableStyleIcon":   DrawTableStyleIcon(); break;
            case "TableUpdate":      DrawTableUpdate(); break;
            case "TableList":        DrawTableList(); break;
            case "LegendIcon":       DrawLegendIcon(); break;

            // Four that the ribbon has always asked for and nothing drew. An unknown kind falls
            // through to the view cube at the bottom of this switch, so those four buttons have been
            // showing a little grey box of the top view since they were put there.
            case "TextStyle":        DrawTextStyleIcon(); break;
            case "NoteTable":        DrawNoteTableIcon(); break;
            case "SurfaceInfo":      DrawSurfaceInfoIcon(); break;
            case "HatchPick":        DrawHatchPickIcon(); break;
            case "ChangeToCurrent": DrawChangeToCurrent(); break;
            case "IsolateLayer":   DrawIsolate(); break;
            case "UnisolateLayer": DrawUnisolate(); break;
            case "FreezeLayer":    DrawSmallStack(); DrawActionMotif("snowflake"); break;
            case "OffLayer":       DrawSmallStack(); DrawActionMotif("bulbOff"); break;
            case "LockLayer":      DrawSmallStack(); DrawActionMotif("lockClosed"); break;
            case "UnlockLayer":    DrawSmallStack(); DrawActionMotif("lockOpen"); break;

            case "BulbOn":  DrawBulb(true); break;
            case "BulbOff": DrawBulb(false); break;
            case "Sun":       DrawSun(); break;
            case "Snowflake": DrawSnowflake(); break;
            case "Viewport":        DrawViewport(false); break;
            case "ViewportFrozen":  DrawViewport(true); break;
            case "LockOpen":   DrawLock(false); break;
            case "LockClosed": DrawLock(true); break;
            case "Printer":    DrawPrinter(true); break;
            case "PrinterOff": DrawPrinter(false); break;

            case "Line":          DrawLineIcon(); break;
            case "Polyline":      DrawPolyline(false); break;
            case "Polyline3D":    DrawPolyline(true); break;
            case "Polygon":       DrawPolygonIcon(); break;
            case "Arc":           DrawArcIcon(); break;
            case "Circle":        DrawCircleIcon(); break;
            case "Rectangle":     DrawRectangleIcon(); break;
            case "Ellipse":       DrawEllipseIcon(); break;
            case "RevisionCloud": DrawRevCloud(); break;

            case "FileNew":      DrawFile("new"); break;
            case "FileOpen":     DrawFolder(); break;
            case "FileSave":     DrawFloppy(false); break;
            case "FileSaveAs":   DrawFloppy(true); break;
            case "FileExport":   DrawFileArrow(true); break;
            case "FileImport":   DrawFileArrow(false); break;
            case "FilePublish":  DrawPublish(); break;
            case "FilePrint":    DrawPrinter(true); break;
            case "FileUtilities":DrawFile("wrench"); break;
            case "Purge":        DrawPurge(); break;
            case "Audit":        DrawAudit(); break;
            case "Recover":      DrawRecover(); break;
            case "FileClose":    DrawFile("close"); break;
            case "FileExit":     DrawExit(); break;
            case "Recent":       DrawRecent(); break;
            case "Undo":         DrawUndoRedo(false); break;
            case "Redo":         DrawUndoRedo(true); break;
            case "ImportArch":   DrawArchConvert(false); break;
            case "ExportArch":   DrawArchConvert(true); break;

            // ---- 3D modelling (Maya/Blender-style shaded solids) ----
            case "Box3D": case "Sphere3D": case "Cylinder3D": case "Cone3D":
            case "Torus3D": case "Wedge3D": case "Pyramid3D": case "Plane3D":
            case "Extrude3D": case "Revolve3D": case "Sweep3D": case "Loft3D":
            case "Union3D": case "Subtract3D": case "Intersect3D":
            case "FilletEdge": case "ChamferEdge": case "Slice3D": case "Shell3D": case "Taper3D":
            case "ToMesh": case "SmoothMesh": case "ReduceMesh": case "Subdivide":
            case "MeshToSurface": case "MeshWeld": case "MeshFlip": case "MeshInfo":
            case "Wireframe": case "Shaded": case "XRay": case "Material":
            case "Move3D": case "Rotate3D": case "Scale3D":
                Draw3D(Kind); break;

            // ---- point cloud ----
            case "CloudImport": case "CloudInfo": case "CloudRemove":
            case "CloudColour": case "CloudDensity": case "CloudShow":
            case "CloudPlane": case "CloudLine": case "CloudTrace":
            case "Cloud3Point": case "CloudSnapshot": case "CloudSection":
                DrawCloudIcon(Kind); break;

            // ---- grading ----
            case "Grading":      DrawSlopeWedge(); break;
            case "FeatureLine":  DrawFeatureLine(); break;
            case "Daylight":     DrawDaylight(); break;
            case "SlopeArrow":   DrawSlopeArrow(); break;
            case "Pond":         DrawPond(); break;
            case "PadGrade":     DrawPadGrade(); break;
            case "CutFillReport":  DrawCutFillReport(); break;
            case "QuickQuantities": DrawQuickQuantities(); break;
            case "QuantityRegions": DrawQuantityRegions(); break;
            case "ShrinkSwell": DrawShrinkSwell(); break;
            case "ColorAnalysis": DrawColorAnalysis(); break;
            case "DepthGrid": DrawDepthGridIcon(); break;
            case "AnalysisLegend": DrawAnalysisLegend(); break;
            case "ControlLine": DrawControlLineIcon(); break;
            case "ControlLines": DrawControlLineList(); break;
            case "ControlEdit": DrawControlEdit(); break;
            case "ControlSlide": DrawControlSlide(); break;
            case "ControlRaise": DrawControlRaise(); break;
            case "ControlVertex": DrawControlVertex(); break;
            case "ControlBalance": DrawControlBalance(); break;
            case "ControlApply": DrawControlApply(); break;
            case "SymbolLibrary": DrawSymbolLibrary(); break;
            case "AddSymbols": DrawAddSymbols(); break;
            case "SymbolList": DrawSymbolList(); break;
            case "SymbolSlide": DrawSymbolSlide(); break;
            case "SymbolSnap": DrawSymbolSnap(); break;
            case "SymbolTurn": DrawSymbolTurn(); break;
            case "SymbolSize": DrawSymbolSize(); break;
            case "SymbolShow": DrawSymbolShow(); break;
            case "SymbolErase": DrawSymbolErase(); break;
            case "SymbolCap": DrawSymbolCap(); break;
            case "ModifyMove": DrawModifyMove(); break;
            case "ModifyCopy": DrawModifyCopy(); break;
            case "ModifyRotate": DrawModifyRotate(); break;
            case "ModifyScale": DrawModifyScale(); break;
            case "ModifyMirror": DrawModifyMirror(); break;
            case "ModifyArray": DrawModifyArray(); break;
            case "ModifyAlign": DrawModifyAlign(); break;
            case "ModifyStretch": DrawModifyStretch(); break;
            case "ModifyExplode": DrawModifyExplode(); break;
            case "ModifyOffset": DrawModifyOffset(); break;
            case "ModifyTrim": DrawModifyTrim(); break;
            case "ModifyExtend": DrawModifyExtend(); break;
            case "ModifyBreak": DrawModifyBreak(); break;
            case "ModifyJoin": DrawModifyJoin(); break;
            case "ModifyLengthen": DrawModifyLengthen(); break;
            case "ModifyFillet": DrawModifyFillet(); break;
            case "ModifyChamfer": DrawModifyChamfer(); break;
            case "CutFillBoundary": DrawCutFillBoundary(); break;
            case "CutFillStyle":    DrawCutFillStyle(); break;
            case "CutFillList":     DrawCutFillList(); break;
            case "CutFillShow":     DrawCutFillShow(); break;
            case "CutFillMove":     DrawCutFillMove(); break;
            case "CutFillErase":    DrawCutFillErase(); break;
            case "ControlCancel": DrawControlCancel(); break;
            case "GradeToDistance":DrawGradeToDistance(); break;
            case "StageStorage":   DrawStageStorage(); break;
            case "PointSettings":  DrawPointSettings(); break;
            case "Point3D":        DrawPoint3D(); break;
            case "Datum":          DrawDatum(); break;
            case "PointSearch":    DrawPointSearch(); break;
            case "LabelAlign":     DrawLabelAlign(); break;
            case "SumpPump":       DrawSumpPump(); break;
            case "DesignLineShow": DrawDesignLineShow(); break;
            case "Geometry3D":     DrawGeometry3D(); break;
            case "Profile":       DrawAssembly(); break;
case "AttachProfile":  DrawAttachProfile(); break;
                        case "Corridor":       DrawCorridor(); break;
            case "Project2D":      DrawProject2D(); break;
            case "Quantities":     DrawQuantities(); break;
            case "Earthwork":      DrawEarthwork(); break;
            case "SurfaceReport":  DrawSurfaceReport(); break;
            case "StreetSection":  DrawStreetSection(); break;
            case "CloudCrop":      DrawCloudCrop(); break;
            case "CloudFilter":    DrawCloudFilter(); break;
            case "CloudGroundSeed": DrawCloudGroundSeed(); break;
            case "CloudGround":    DrawCloudGround(); break;
            case "CloudHideAbove": DrawCloudHideAbove(); break;
            case "CloudGroundSurface": DrawCloudGroundSurface(); break;
            case "CloudContours":  DrawCloudContours(); break;
            case "CloudSelPolygon": DrawCloudSelPolygon(); break;
            case "CloudSelLasso":   DrawCloudSelLasso(); break;
            case "CloudSelBrush":   DrawCloudSelBrush(); break;
            case "CloudSelInvert":  DrawCloudSelInvert(); break;
            case "CloudSelClear":   DrawCloudSelClear(); break;
            case "CloudSelDelete":  DrawCloudSelDelete(); break;
            case "CloudIsolate":    DrawCloudIsolate(); break;
            case "CloudUnisolate":  DrawCloudUnisolate(); break;
            case "CoordLabel":     DrawCoordLabel(); break;
            case "ViewportLock":   DrawViewportLock(); break;
            case "NetworkReport":  DrawNetworkReport(); break;
            case "ParkingCount":   DrawParkingCount(); break;
            case "SheetCopy":      DrawSheetCopy(); break;
            case "EditAnnotation": DrawEditAnnotation(); break;
            case "MoveAnnotation": DrawMoveAnnotation(); break;
            case "Traverse":       DrawTraverse(); break;
            case "MapVicinity":    DrawMapVicinity(); break;
            case "MapSetup":       DrawMapSetup(); break;
            case "MapDetails":     DrawMapDetails(); break;
            case "MapModels":      DrawMapModels(); break;
            case "CloudCurrent":   DrawCloudCurrent(); break;
            case "SurfaceLine":    DrawSurfaceLine(); break;

            // ---- the profile builder's palette ----
            case "PaletteProfiles":  DrawPaletteProfiles(); break;
            case "PaletteLanes":     DrawPaletteLanes(); break;
            case "PaletteShoulders": DrawPaletteShoulders(); break;
            case "PaletteCurbs":     DrawPaletteCurbs(); break;
            case "PaletteBehind":    DrawPaletteBehind(); break;
            case "PaletteDaylight":  DrawPaletteDaylight(); break;
            case "PaletteRamps":     DrawPaletteRamps(); break;

            // ---- section details ----
            case "SectionDetail":    DrawSectionDetail(); break;
            case "DetailExport":     DrawDetailExport(); break;

            // ---- street ----
            case "Centerline":   DrawCenterline(); break;
            case "RoadProfile":  DrawProfile(); break;
            case "CrossSection": DrawCrossSection(); break;
            case "CurbReturn":   DrawCurbReturn(); break;
            case "Intersection": DrawIntersection(); break;
            case "Superelevation": DrawSuperelevation(); break;

            // ---- pipes: storm / sewer / pressure ----
            case "CatchBasin":   DrawCatchBasin(); break;
            case "Manhole":      DrawManhole(false); break;
            case "SewerManhole": DrawManhole(true); break;
            case "PipeRun":      DrawPipeRun(F("#5AA9FF")); break;
            case "SewerPipe":    DrawPipeRun(F("#8FBF63")); break;
            case "PressurePipe": DrawPipeRun(F("#F09A55")); break;
            case "Culvert":      DrawCulvert(); break;
            case "Outfall":      DrawOutfall(); break;

            // The drainage design set. Blue for the water, teal for what it runs between.
            case "Hydrology":      DrawHydrology(); break;
            case "DrainParts":     DrawDrainParts(); break;
            case "DrainMove":      DrawDrainMove(); break;
            case "DrainBranch":    DrawDrainBranch(); break;
            case "DrainFitting":   DrawDrainFitting(); break;
            case "Dissipator":     DrawDissipator(); break;
            case "DrainAnalyse":   DrawDrainAnalyse(); break;
            case "GenerateDrain":  DrawGenerateDrain(); break;
            case "DrainLabels":    DrawDrainLabels(); break;
            case "DrainSchedule":  DrawDrainSchedule(); break;
            case "DrainTakeoff":      DrawDrainTakeoff(); break;
            case "DrainStale":        DrawDrainStale(); break;
            case "DrainRebuild":      DrawDrainRebuild(); break;
            case "DrainLog":          DrawDrainLog(); break;
            case "DrainLegend":       DrawDrainLegend(); break;
            case "DrainRedraw":       DrawDrainRedraw(); break;
            case "SewerProfile":      DrawSewerProfile(); break;
            case "ManholeSchedule":   DrawManholeSchedule(); break;
            case "SewerSchedule":     DrawSewerSchedule(); break;
            case "SewerLoadTable":    DrawSewerLoadTable(); break;
            case "SewerLoadList":     DrawSewerLoadList(); break;
            case "SewerCheck":        DrawSewerCheck(); break;
            case "PressureProfile":   DrawPressureProfile(); break;
            case "ValveSchedule":     DrawValveSchedule(); break;
            case "PressureSchedule":  DrawPressureSchedule(); break;
            case "ThrustSchedule":    DrawThrustSchedule(); break;
            case "WaterDemandList":   DrawWaterDemandList(); break;
            case "PressureCheck":     DrawPressureCheck(); break;
            case "ParkingUseList":    DrawParkingUseList(); break;
            case "ParkingCheck":      DrawParkingCheck(); break;
            case "TableErase":        DrawTableErase(); break;
            case "NoteMoved":         DrawNoteMoved(); break;
            case "NoteReset":         DrawNoteReset(); break;
            case "DrainTree":      DrawDrainTree(); break;
            case "DrainWarnings":  DrawDrainWarnings(); break;
            case "DrainProfile":   DrawDrainProfile(); break;
            case "Cleanout":     DrawCleanout(); break;
            case "SewerLoading":  DrawSewerLoading(); break;
            case "SewerRun":      DrawSewerRun(); break;
            case "SewerLateral":  DrawSewerLateral(); break;
            case "WaterDemand":     DrawWaterDemand(); break;
            case "PressureGauge":   DrawPressureGauge(); break;
            case "PressureWarnings": DrawPressureWarnings(); break;
            case "WaterSupply":     DrawWaterSupply(); break;
            case "WaterRun":        DrawWaterRun(); break;
            case "ParkingUse":      DrawParkingUse(); break;
            case "ParkingField":    DrawParkingField(); break;
            case "ParkingAisle":    DrawParkingAisle(); break;
            case "ParkingEntrance": DrawParkingEntrance(); break;
            case "ParkingStripe":   DrawParkingStripe(); break;
            case "ParkingSign":     DrawParkingSign(); break;
            case "AccessibleRoute": DrawAccessibleRoute(); break;
            case "EvReach":         DrawEvReach(); break;
            case "MarkingMaterial": DrawMarkingMaterial(); break;
            case "FireLane":        DrawFireLane(); break;
            case "BicycleRack":     DrawBicycleRack(); break;
            case "EvStall":         DrawEvStall(); break;
            case "ParkingSlope":    DrawParkingSlope(); break;
            case "ParkingWarnings": DrawParkingWarnings(); break;
            case "SewerAnalyse":  DrawSewerAnalyse(); break;
            case "SewerWarnings": DrawSewerWarnings(); break;
            case "Valve":        DrawValve(); break;
            case "Hydrant":      DrawHydrant(); break;
            case "Fitting":      DrawFitting(); break;

            // ---- parking ----
            case "ParkingStall": DrawParking(false); break;
            case "AccessibleStall": DrawParking(true); break;
            case "ParkingIsland": DrawIsland(); break;
            case "WheelStop":    DrawWheelStop(); break;

            case "Sheet":        DrawSheet(false); break;
            case "NewSheet":     DrawSheet(true); break;
            case "SheetViewport":    DrawViewportIcon(false); break;
            case "SheetViewportFit": DrawViewportIcon(true); break;
            case "TitleBlock":   DrawTitleBlock(); break;
            case "SheetSet":     DrawSheetSet(); break;
            case "PageSetup":    DrawPageSetup(); break;
            case "SheetSize": case "SheetRename": case "SheetDelete":
            case "VpScale": case "VpPan": case "VpDelete":
            case "SheetFields": case "NorthArrow": case "ScaleBar":
            case "PlotSheet": case "BatchPlot":
                DrawSheetTool(Kind); break;

            // ---- work planes ----
            case "PlaneXY":     DrawWorkPlane("xy"); break;
            case "PlaneXZ":     DrawWorkPlane("xz"); break;
            case "PlaneYZ":     DrawWorkPlane("yz"); break;
            case "PlaneFace":   DrawWorkPlane("face"); break;
            case "Plane3Point": DrawWorkPlane("3pt"); break;
            case "PlaneOffset": DrawWorkPlane("offset"); break;
            case "PlaneAlign":  DrawWorkPlane("align"); break;
            case "PlaneReset":  DrawWorkPlane("reset"); break;
            case "PlaneTilt":   DrawWorkPlane("tilt"); break;
            case "PlaneLevel":  DrawWorkPlane("level"); break;

            case "Layout1":  DrawLayout(1); break;
            case "Layout2V": DrawLayout(2); break;
            case "Layout2H": DrawLayout(3); break;
            case "Layout4":  DrawLayout(4); break;

            case "ZoomExtents": DrawZoom("extents"); break;
            case "ZoomWindow":  DrawZoom("window"); break;
            case "ZoomObject":  DrawZoom("object"); break;
            case "ZoomPrev":    DrawZoom("previous"); break;

            case "ViewPlan": case "ViewTop": case "ViewFront": case "ViewRight": case "ViewIso":
            case "ViewSave": case "ViewRestore": case "ViewManager":
            case "IsolateObject": case "HideObject": case "Unisolate":
            case "PanelLeft": case "PanelRight": case "PanelBottom":
            case "Regen": case "VicinityMap":
                DrawViewTool(Kind); break;

            case "SurfaceBands": case "SurfaceSlopeMap": case "SurfacePlain":
            case "SurfaceArrows": case "SurfaceFlow": case "SurfaceFlowClear":
            case "SurfaceVolume":
                DrawSurfaceAnalysis(Kind); break;

            // ---- Annotate ----
            case "AnnText":      DrawAnnotateIcon("text"); break;
            case "AnnLeader":    DrawAnnotateIcon("leader"); break;
            case "AnnStyle":     DrawAnnotateIcon("style"); break;
            case "DimLinear":    DrawAnnotateIcon("linear"); break;
            case "DimAligned":   DrawAnnotateIcon("aligned"); break;
            case "DimAngular":   DrawAnnotateIcon("angular"); break;
            case "DimRadius":    DrawAnnotateIcon("radius"); break;
            case "DimDiameter":  DrawAnnotateIcon("diameter"); break;
            case "SpotElev":     DrawAnnotateIcon("spot"); break;
            case "BearingLabel": DrawAnnotateIcon("bearing"); break;
            case "SlopeLabelAnn":DrawAnnotateIcon("slope"); break;
            case "AreaLabel":    DrawAnnotateIcon("area"); break;
            case "AnnErase":     DrawAnnotateIcon("erase"); break;

            // ---- Sections ----
            case "SampleLines":   DrawSectionIcon("sample"); break;
            case "StationLine":   DrawSectionIcon("station"); break;
            case "SectionSwath":  DrawSectionIcon("swath"); break;
            case "SectionView":   DrawSectionIcon("view"); break;
            case "SectionUpdate": DrawSectionIcon("update"); break;
            case "SectionClear":  DrawSectionIcon("clear"); break;
            case "CutFill":       DrawSectionIcon("cutfill"); break;
            case "VolumeTable":   DrawSectionIcon("table"); break;

            // ---- Surfaces ----
            case "SurfaceNew":      DrawSurfaceIcon("new"); break;
            case "SurfaceTin":      DrawSurfaceIcon("tin"); break;
            case "SurfaceContour":  DrawSurfaceIcon("contour"); break;
            case "SurfaceSlope":    DrawSurfaceIcon("slope"); break;
            case "SurfaceElevation":DrawSurfaceIcon("elev"); break;
            case "SurfaceRebuild":  DrawSurfaceIcon("rebuild"); break;
            case "SurfaceCurrent":  DrawSurfaceIcon("current"); break;
            case "SurfaceMask":     DrawSurfaceIcon("mask"); break;
            case "SurfaceBoundary": DrawSurfaceIcon("boundary"); break;
            case "SurfaceSmooth":   DrawSurfaceIcon("smooth"); break;
            case "SurfaceSimplify": DrawSurfaceIcon("simplify"); break;
            case "SurfaceRaise":    DrawSurfaceIcon("raise"); break;
            case "SurfaceAddLine":  DrawSurfaceIcon("addline"); break;
            case "SurfaceSwapEdge": DrawSurfaceIcon("swap"); break;
            case "SurfaceAddPoint": DrawSurfaceIcon("addpoint"); break;
            case "SurfaceMovePoint":DrawSurfaceIcon("movepoint"); break;
            case "SurfaceDelPoint": DrawSurfaceIcon("delpoint"); break;

            // ---- Survey: lines ----
            case "LineBearing":    DrawSurveyLine("bearing"); break;
            case "LineAzimuth":    DrawSurveyLine("azimuth"); break;
            case "LineAngle":      DrawSurveyLine("angle"); break;
            case "LineDeflection": DrawSurveyLine("deflection"); break;
            case "LineTangent":    DrawSurveyLine("tangent"); break;
            case "StationOffset":  DrawSurveyLine("stationoffset"); break;
            case "LineByPoints":   DrawSurveyLine("bypoints"); break;

            // ---- Survey: curves ----
            case "CurveFromEnd":   DrawSurveyCurve("fromend"); break;
            case "CurveByRadius":  DrawSurveyCurve("radius"); break;
            case "VerticalCurve":  DrawSurveyCurve("vertical"); break;
            case "NonTangentCurve": DrawNonTangentCurve(); break;

            // ---- Survey: points ----
            case "PointCreate":    DrawSurveyPoint("create"); break;
            case "PointImport":    DrawSurveyPoint("import"); break;
            case "PointExport":    DrawSurveyPoint("export"); break;
            case "PointGroups":    DrawSurveyPoint("groups"); break;
            case "PointEdit":      DrawSurveyPoint("edit"); break;

            // ---- Survey: calcs ----
            case "ClosureCalc":    DrawSurveyCalc("closure"); break;
            case "ParcelCalc":     DrawSurveyCalc("parcel"); break;
            case "TraverseCalc":   DrawSurveyCalc("traverse"); break;
            case "InverseCalc":    DrawSurveyCalc("inverse"); break;

            // ---- Survey: easements & labels ----
            case "EasementArea":   DrawEasement("delineate"); break;
            case "EasementTable":  DrawEasement("table"); break;
            case "LabelCreator":   DrawSurveyLabel("creator"); break;
            case "LabelSeparation":DrawSurveyLabel("separation"); break;
            case "LabelShrinkGrow":DrawSurveyLabel("shrinkgrow"); break;

            // ---- Survey: parcels ----
            case "ParcelCreate":    DrawParcel("create"); break;
            case "ParcelLayout":    DrawParcel("layout"); break;
            case "ParcelSubdivide": DrawParcel("subdivide"); break;
            case "ParcelMerge":     DrawParcel("merge"); break;
            case "ParcelSplit":     DrawParcel("split"); break;
            case "ParcelRenumber":  DrawParcel("renumber"); break;
            case "ParcelTable":     DrawParcel("table"); break;
            case "ParcelArea":      DrawParcel("area"); break;

            // ---- Survey: boundary ----
            case "DeedCall":        DrawBoundary("deedcall"); break;
            case "BoundaryLines":   DrawBoundary("fromlines"); break;
            case "Adjoiner":        DrawBoundary("adjoiner"); break;
            case "MonumentSet":     DrawBoundary("setmonument"); break;
            case "MonumentFound":   DrawBoundary("foundmonument"); break;
            case "BoundaryClose":   DrawBoundary("close"); break;
            case "RecordMeasured":  DrawBoundary("recordmeasured"); break;
            case "LegalDescription":DrawBoundary("legal"); break;

            case "Refresh":  DrawRefresh(); break;
            case "Settings": DrawSettings(); break;
            case "Search":   DrawSearch(); break;
            case "Chevron":  DrawChevron(); break;

            case "TimeOfConcentration": DrawTimeOfConcentration(); break;
            case "RainCurve":        DrawRainCurve(); break;
            case "Hydrograph":       DrawHydrograph(); break;
            case "BasinOutlet":      DrawBasinOutlet(); break;
            case "BasinRoute":       DrawBasinRoute(); break;
            case "InletSpacing":     DrawInletSpacing(); break;
            case "InletBypass":      DrawInletBypass(); break;
            case "DropManhole":      DrawDropManhole(); break;
            case "SewerRegrade":     DrawSewerRegrade(); break;
            case "Sulphide":         DrawSulphide(); break;
            case "WetWell":          DrawWetWell(); break;
            case "PumpStation":      DrawPumpStation(); break;
            case "LoopSolve":        DrawLoopSolve(); break;
            case "PressureZone":     DrawPressureZone(); break;
            case "Building":         DrawBuilding(); break;
            case "HoseLay":          DrawHoseLay(); break;

            case "Channel": DrawChannelIcon(); break;
            case "ChannelFlow": DrawChannelFlow(); break;
            case "ChannelProfile": DrawChannelProfile(); break;
            case "CulvertCheck": DrawCulvertCheck(); break;
            case "BasinObject": DrawBasinObject(); break;

            // The drafting modes on the status bar, one per function key.
            case "SnapObject" or "SnapObject3D" or "GridOn" or "OrthoMode"
                 or "PolarMode" or "SnapGrid" or "SnapTracking" or "DynamicInput":
                DrawDraftingMode(Kind);
                break;

            default: DrawOrtho("Top"); break;
        }
    }

    // ===================== view cubes =====================
    private void DrawOrtho(string kind)
    {
        AddFace(TopFace, null, Edge, 1.0, false);
        AddFace(LeftFace, null, Edge, 1.0, false);
        AddFace(RightFace, null, Edge, 1.0, false);

        (Point[] face, bool near) = kind switch
        {
            "Top"    => (TopFace, true),
            "Bottom" => (TopFace, false),
            "Front"  => (LeftFace, true),
            "Back"   => (LeftFace, false),
            "Right"  => (RightFace, true),
            "Left"   => (RightFace, false),
            _        => (TopFace, true),
        };
        if (near) AddFace(face, AccentFil, Accent, 1.5, false);
        else      AddFace(face, null, Accent, 1.5, true);
    }

    private void DrawIso(string kind)
    {
        AddFace(TopFace, IsoTop, Edge, 1.0, false);
        AddFace(LeftFace, IsoLeft, Edge, 1.0, false);
        AddFace(RightFace, IsoRight, Edge, 1.0, false);
        Point dot = kind switch { "IsoSW" => V4, "IsoSE" => V2, "IsoNE" => V1, "IsoNW" => V5, _ => Cc };
        AddDot(dot, Gold, 4.4);
    }

    private void DrawCamera()
    {
        var body = new Rectangle { Width = 17, Height = 11, RadiusX = 2, RadiusY = 2, Stroke = Edge, StrokeThickness = 1.4, Fill = Glass };
        Canvas.SetLeft(body, 3.5); Canvas.SetTop(body, 8.5); Root.Children.Add(body);
        var bump = new Polygon { Stroke = Edge, StrokeThickness = 1.4, Fill = Glass, StrokeLineJoin = PenLineJoin.Round };
        foreach (var p in new[] { new Point(8.5, 8.5), new Point(10, 6), new Point(14.5, 6), new Point(16, 8.5) }) bump.Points.Add(p);
        Root.Children.Add(bump);
        var lens = new Ellipse { Width = 7, Height = 7, Stroke = Accent, StrokeThickness = 1.5, Fill = AccentFil };
        Canvas.SetLeft(lens, 8.5); Canvas.SetTop(lens, 10.5); Root.Children.Add(lens);
        AddDot(new Point(18.5, 11.5), Gold, 2.2);
    }

    // ===================== layer icons =====================
    private static Point[] Plate(double cy) => new[] { new Point(10.5, cy - 3.6), new Point(18, cy), new Point(10.5, cy + 3.6), new Point(3, cy) };

    private void DrawLayers(Brush topFill, string badge)
    {
        AddFace(Plate(15.5), PlateDk, EdgeDeep, 1.1, false);
        AddFace(Plate(11.5), PlateMd, EdgeDeep, 1.1, false);
        AddFace(Plate(7.5), ReferenceEquals(topFill, PlateMd) ? (Brush)TealFil : topFill, Edge, 1.2, false);
        // top-face highlight
        P("M3.4,7.5 L10.5,3.9 L17.6,7.5", null, F("#77FFFFFF"), 1.2);
        if (badge != "") DrawBadge(badge);
    }

    private void DrawBadge(string kind)
    {
        var c = new Point(18, 17.5);
        Brush bg = kind == "x" ? RedFil : GreenFil;
        var ring = new Ellipse { Width = 10.4, Height = 10.4, Fill = bg, Stroke = F("#1B1F25"), StrokeThickness = 1.1 };
        Canvas.SetLeft(ring, c.X - 5.2); Canvas.SetTop(ring, c.Y - 5.2); Root.Children.Add(ring);
        switch (kind)
        {
            case "plus":  Ln(c.X, c.Y - 2.4, c.X, c.Y + 2.4, White, 1.6); Ln(c.X - 2.4, c.Y, c.X + 2.4, c.Y, White, 1.6); break;
            case "x":     Ln(c.X - 2, c.Y - 2, c.X + 2, c.Y + 2, White, 1.6); Ln(c.X + 2, c.Y - 2, c.X - 2, c.Y + 2, White, 1.6); break;
            case "check": P($"M{c.X - 2.3},{c.Y} L{c.X - 0.6},{c.Y + 1.8} L{c.X + 2.4},{c.Y - 1.9}", null, White, 1.7); break;
        }
    }

    /// <summary>
    /// A layer group: the same stack of layers with a ring drawn round it.
    ///
    /// The ring is dashed because a group is a way of referring to layers, not a thing that
    /// holds them - nothing is really inside it, and the layers go on belonging to the
    /// drawing whatever happens to the group.
    /// </summary>
    private void DrawLayerGroup(string badge)
    {
        AddFace(Plate(15.5), PlateDk, EdgeDeep, 1.1, false);
        AddFace(Plate(11.5), PlateMd, EdgeDeep, 1.1, false);
        AddFace(Plate(7.5), TealFil, Edge, 1.2, false);

        // The stack runs 3 to 18 across and 3.9 to 19.1 down, so a ring 18.6 square set at
        // 1.2, 2.2 clears it by about a pixel and a half all round.
        var ring = new Rectangle
        {
            Width = 18.6, Height = 18.6, RadiusX = 3.4, RadiusY = 3.4,
            Stroke = Accent, StrokeThickness = 1.2,
            StrokeDashArray = new DoubleCollection { 2, 1.5 },
        };
        Canvas.SetLeft(ring, 1.2);
        Canvas.SetTop(ring, 2.2);
        Root.Children.Add(ring);

        if (badge != "") DrawBadge(badge);
    }

    /// <summary>
    /// A saved layer state: the stack of layers with some of them put away.
    ///
    /// Two plates on and one dimmed and set aside, because that is what a state is - a record of which
    /// layers were being looked at and which were not. A disc or a camera would say "saved" and not say
    /// what was saved, and the whole point of the icon is that this one is about the layer list and the
    /// one beside it is about layer groups.
    /// </summary>
    private void DrawLayerState()
    {
        // The two being looked at, in the usual stack.
        AddFace(Plate(13.5), PlateMd, EdgeDeep, 1.1, false);
        AddFace(Plate(9.5), TealFil, Edge, 1.2, false);

        // And one set aside and dimmed, the state's record of what is off. Drawn as the same plate shape
        // so it reads as one of the same family rather than as a different object. Shifted by moving its
        // points, because Plate hands back the corners rather than a shape to transform.
        AddFace(Plate(9.5).Select(pt => new Point(pt.X - 6.5, pt.Y - 7.0)).ToArray(),
                F("#2E9AA7B6"), F("#779AA7B6"), 1.0, false);

        // The gold mark that says it has been taken down, over the corner where there is room.
        Circ(19.2, 5.2, 3.6, GoldFil, GoldDeep, 1.2);
        P("M17.5,5.3 L18.8,6.6 L21.0,3.9", null, F("#FF20242B"), 1.5);
    }

    /// <summary>
    /// Text style: a letter with the height it is lettered to marked against it.
    ///
    /// The dimension is the point of it. A plain letter A would say "text"; what this command sets is how
    /// big the text is, which is a measurement and is drawn as one.
    /// </summary>
    private void DrawTextStyleIcon()
    {
        // The letter, as strokes rather than as a glyph, so it is the same at any size and in any font.
        P("M6,19 L11,5 L16,19", null, Edge, 2);
        Ln(8.2, 14, 13.8, 14, Edge, 1.6);

        // The height, dimensioned off to the right the way a draughtsman marks one.
        Ln(20, 5, 20, 19, Gold, 1.3);
        P("M18.4,6.6 L20,5 L21.6,6.6", null, Gold, 1.3);
        P("M18.4,17.4 L20,19 L21.6,17.4", null, Gold, 1.3);

        // The witness lines it is measured between.
        Ln(16.8, 5, 22.6, 5, F("#88F5B840"), 0.9);
        Ln(16.8, 19, 22.6, 19, F("#88F5B840"), 0.9);
    }

    /// <summary>
    /// The construction note table: numbered rows, which is what a note table is.
    ///
    /// The numbers in their bubbles down the left, because that is how the table is read — a bubble on the
    /// plan sends you to a number here, and the number is the thing being looked up.
    /// </summary>
    private void DrawNoteTableIcon()
    {
        Rect(2.5, 4, 19, 16, Glass, EdgeDeep, 1.3);

        // Three numbered rows: the bubble, then the wording beside it.
        double[] rows = { 8.0, 12.5, 17.0 };

        for (int i = 0; i < rows.Length; i++)
        {
            Circ(6.5, rows[i], 2.5, GoldFil, GoldDeep, 1.2);
            Ln(10.5, rows[i], i == 2 ? 15.5 : 18.5, rows[i], Edge, 1.5);
        }

        // The heading, ruled off.
        Ln(2.5, 5.6, 21.5, 5.6, Accent, 1.4);
    }

    /// <summary>
    /// A surface reported on: the triangles with a figure read off them.
    ///
    /// The triangulation says which surface, and the gold reading says that the command produces numbers
    /// about it rather than changing it.
    /// </summary>
    private void DrawSurfaceInfoIcon()
    {
        // A small mesh, the shape the rest of the surface icons use.
        P("M2.5,18 L8,8.5 L13.5,18 Z", F("#2E3FC5B7"), Teal, 1.2);
        P("M8,8.5 L13.5,18 L19,8.5 Z", F("#1A3FC5B7"), Teal, 1.2);
        P("M13.5,18 L19,8.5 L22.5,18 Z", F("#2E3FC5B7"), Teal, 1.2);

        // The reading taken off it.
        Circ(18.5, 6, 4.6, GoldFil, GoldDeep, 1.3);
        Ln(18.5, 4.1, 18.5, 4.3, F("#FF20242B"), 1.7);
        Ln(18.5, 5.6, 18.5, 8.2, F("#FF20242B"), 1.7);
    }

    /// <summary>
    /// Picking a hatch pattern: three swatches with one chosen.
    ///
    /// Three and not one, because the command is a choice between patterns — one swatch would say "hatch"
    /// and this button says "which hatch".
    /// </summary>
    private void DrawHatchPickIcon()
    {
        // Two unchosen swatches behind.
        Rect(3, 4, 7, 7, Glass, EdgeDeep, 1.1);
        Ln(3.4, 10.6, 9.6, 4.4, F("#889AA7B6"), 0.9);
        Ln(3.4, 7.6, 6.6, 4.4, F("#889AA7B6"), 0.9);

        Rect(14, 4, 7, 7, Glass, EdgeDeep, 1.1);
        Ln(14, 7.5, 21, 7.5, F("#889AA7B6"), 0.9);
        Ln(14, 5.5, 21, 5.5, F("#889AA7B6"), 0.9);
        Ln(14, 9.5, 21, 9.5, F("#889AA7B6"), 0.9);

        // And the one picked, in front and ringed.
        Rect(8, 13, 9, 9, F("#333E8EF7"), Accent, 1.4);
        Ln(8.4, 21.6, 16.6, 13.4, F("#AA3E8EF7"), 1);
        Ln(8.4, 17.6, 12.6, 13.4, F("#AA3E8EF7"), 1);
        Ln(12.4, 21.6, 16.6, 17.4, F("#AA3E8EF7"), 1);

        AddDot(new Point(17.5, 13.5), Gold, 3.4);
    }

    /// <summary>
    /// A table being put down: a ruled grid with a corner being placed.
    ///
    /// Ruled and not a plain box, because a table is the thing in this program that has rules — and the
    /// crosshair at its top-left corner is what the command actually asks for, which is where it goes.
    /// </summary>
    private void DrawTablePlace()
    {
        Rect(6, 6, 16, 15, Glass, EdgeDeep, 1.3);

        // The heading row, filled, which is what tells a table from a window.
        P("M6,6 L22,6 L22,10 L6,10 Z", F("#333E8EF7"), null, 0);
        Ln(6, 10, 22, 10, Accent, 1.4);

        // Two column rules and two row rules.
        Ln(13, 6, 13, 21, F("#779AA7B6"), 1);
        Ln(18, 6, 18, 21, F("#779AA7B6"), 1);
        Ln(6, 14.5, 22, 14.5, F("#779AA7B6"), 1);
        Ln(6, 18, 22, 18, F("#779AA7B6"), 1);

        // The corner being picked.
        Ln(2, 6, 9, 6, Gold, 1.6);
        Ln(6, 2, 6, 9, Gold, 1.6);
        AddDot(new Point(6, 6), Gold, 3.2);
    }

    /// <summary>
    /// How a table is set: the grid with a pen across it.
    ///
    /// A pen rather than a cog, because a cog means preferences and this is not preferences — it is how the
    /// rules, the lettering and the spacing are drawn, which is a draughting decision.
    /// </summary>
    private void DrawTableStyleIcon()
    {
        Rect(2.5, 5, 15, 14, Glass, EdgeDeep, 1.3);
        P("M2.5,5 L17.5,5 L17.5,8.6 L2.5,8.6 Z", F("#333E8EF7"), null, 0);
        Ln(2.5, 8.6, 17.5, 8.6, Accent, 1.3);
        Ln(10, 5, 10, 19, F("#779AA7B6"), 1);
        Ln(2.5, 13.8, 17.5, 13.8, F("#779AA7B6"), 1);

        // The pen, nib down over the bottom right.
        P("M14,21.5 L21.5,14 L23,15.5 L15.5,23 Z", GoldFil, GoldDeep, 1.2);
        P("M14,21.5 L15.5,23 L12.8,23.8 Z", F("#FF20242B"), GoldDeep, 1.1);
    }

    /// <summary>A table brought up to date: the grid with the arrows that mean it is read again.</summary>
    private void DrawTableUpdate()
    {
        Rect(2.5, 4, 15, 13, Glass, EdgeDeep, 1.3);
        P("M2.5,4 L17.5,4 L17.5,7.6 L2.5,7.6 Z", F("#333E8EF7"), null, 0);
        Ln(2.5, 7.6, 17.5, 7.6, Accent, 1.3);
        Ln(10, 4, 10, 17, F("#779AA7B6"), 1);
        Ln(2.5, 12.3, 17.5, 12.3, F("#779AA7B6"), 1);

        // Round again, which is what an update is: the figures read off the model a second time.
        P("M14.5,20.5 A5.5,5.5 0 1 1 20,15", null, Teal, 1.8);
        P("M17.8,15.3 L20.3,14.6 L21,17.1", null, Teal, 1.6);
    }

    /// <summary>What tables are on the drawing: two of them, one behind the other.</summary>
    private void DrawTableList()
    {
        // The one behind, offset, so it reads as more than one.
        Rect(7, 3, 14, 12, F("#1A9AA7B6"), F("#779AA7B6"), 1.1);

        Rect(3, 8, 14, 13, Glass, EdgeDeep, 1.3);
        P("M3,8 L17,8 L17,11.4 L3,11.4 Z", F("#333E8EF7"), null, 0);
        Ln(3, 11.4, 17, 11.4, Accent, 1.3);
        Ln(10, 8, 10, 21, F("#779AA7B6"), 1);
        Ln(3, 16.2, 17, 16.2, F("#779AA7B6"), 1);
    }

    /// <summary>
    /// A legend: a key of swatches against what each one means.
    ///
    /// Swatches and not a grid, because that is the difference between a legend and a schedule — a legend is
    /// read down, one symbol at a time, and drawing it as a ruled table would say the wrong thing about how
    /// it is used.
    /// </summary>
    private void DrawLegendIcon()
    {
        // Three keys: a colour, a hatch and a line, which is what a legend on a civil plan carries.
        Rect(3, 4.5, 5, 5, TealFil, Teal, 1.2);
        Ln(10.5, 7, 21, 7, Edge, 1.8);

        Rect(3, 11.5, 5, 5, Glass, EdgeDeep, 1.2);
        Ln(3.4, 15.6, 7.6, 11.4, F("#889AA7B6"), 0.9);
        Ln(3.4, 13.4, 5.6, 11.4, F("#889AA7B6"), 0.9);
        Ln(5.4, 16.6, 7.6, 14.4, F("#889AA7B6"), 0.9);
        Ln(10.5, 14, 19, 14, Edge, 1.8);

        var dashed = new Line
        {
            X1 = 3, Y1 = 20.5, X2 = 8, Y2 = 20.5,
            Stroke = Gold, StrokeThickness = 1.8,
            StrokeDashArray = new DoubleCollection { 1.6, 1.2 },
            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
        };
        Root.Children.Add(dashed);

        Ln(10.5, 20.5, 17, 20.5, Edge, 1.8);
    }

    /// <summary>
    /// A berm in section: a flat top with the ground running under it and the side slopes falling away.
    ///
    /// In section rather than in plan for the same reason the wall is: in plan a berm is four parallel
    /// lines, and so is a road.
    /// </summary>
    private void DrawBerm()
    {
        // The ground it sits on, sloping gently.
        P("M1.5,17.5 L22.5,15.5", null, EdgeDeep, 1.2);

        // The mound: toe, up the batter, flat across the top, down the other side.
        P("M3,17.2 L8.2,7.5 L15,7.5 L21,16.3 Z", G("#8FBF63", "#5E8A3C"), Green, 1.3);

        // The flat top called out, because that is the thing the width is given for.
        Ln(8.2, 7.5, 15, 7.5, White, 1.4);

        // And a hatch or two on the faces, the way a section is drawn.
        Ln(5.0, 13.0, 6.6, 13.0, F("#55FFFFFF"), 0.8);
        Ln(16.6, 12.0, 18.3, 12.0, F("#55FFFFFF"), 0.8);
    }

    // ================= grading: rules, walls and notes =================
    /// <summary>
    /// The grading palette: the layer stack with three sliders beside it.
    ///
    /// Sliders rather than a cog, because a cog means preferences and this is not preferences - it is
    /// the design rules the next slope will be run to, which is a different thing and used far more
    /// often.
    /// </summary>
    private void DrawGradingRules()
    {
        AddFace(Plate(16.5), PlateDk, EdgeDeep, 1.0, false);
        AddFace(Plate(12.5), TealFil, Edge, 1.1, false);
        P("M3.4,12.5 L10.5,8.9 L17.6,12.5", null, F("#77FFFFFF"), 1.1);

        // Three slider tracks above it, each with its handle at a different setting.
        double[] at = { 7.5, 13, 10.5 };
        for (int i = 0; i < 3; i++)
        {
            double y = 2.5 + i * 2.6;
            Ln(4, y, 17, y, Dim, 1.3);
            AddDot(new Point(at[i], y), Gold, 3.4);
        }
    }

    /// <summary>
    /// A retaining wall in section: battered face, footing, and the ground it holds back.
    ///
    /// In section and not in plan, because a wall in plan is two parallel lines and so is everything
    /// else on a grading plan.
    /// </summary>
    private void DrawRetainingWall()
    {
        // The retained ground behind it, high on the left.
        P("M2,8 L9,8 L9.8,19 L2,19 Z", G("#6E5A43", "#4A3B2A"), null, 0);

        // The footing, then the stem leaning back into what it holds.
        Rect(7.2, 17, 8.6, 2.4, G("#C9CED6", "#9AA1AC"), EdgeDeep, 1.0);
        P("M9.3,6 L13.2,6 L14.1,17 L9.8,17 Z", G("#E2E6EC", "#B4BBC5"), EdgeDeep, 1.0);

        // Courses on the face, so it reads as block rather than as a slab.
        for (int i = 0; i < 4; i++) Ln(9.45 + i * 0.22, 8.6 + i * 2.6, 13.6 - i * 0.05, 8.6 + i * 2.6, EdgeDeep, 0.7);

        // The lower ground in front, and a weep at the foot.
        P("M14.1,15 L21,15 L21,19 L14.1,19 Z", G("#6E5A43", "#4A3B2A"), null, 0);
        AddDot(new Point(14.6, 16.1), Ice, 2.0);
    }

    /// <summary>
    /// A construction note bubble: a number in a circle on a leader.
    ///
    /// The number is drawn as a real numeral rather than suggested with a stroke, because a bubble
    /// with a squiggle in it is a bubble, and a bubble with a 3 in it is a construction note.
    /// </summary>
    private void DrawConstructionNote()
    {
        // The leader, from the thing being labelled up to the bubble.
        Ln(3.5, 19.5, 9, 13.5, Gold, 1.4);
        AddDot(new Point(3.5, 19.5), Gold, 2.6);

        var ring = new Ellipse
        {
            Width = 13.4, Height = 13.4,
            Fill = G("#2A2F36", "#1E2227"),
            Stroke = Gold, StrokeThickness = 1.5,
        };
        Canvas.SetLeft(ring, 7.6);
        Canvas.SetTop(ring, 2.2);
        Root.Children.Add(ring);

        Txt("3", 11.6, 4.6, Gold, 10.5);
    }

    /// <summary>The note legend: a numbered list, bubbles down the left.</summary>
    private void DrawNoteLegend()
    {
        Rect(2.5, 2.5, 19, 19, G("#2A2F36", "#1E2227"), EdgeDeep, 1.0);

        for (int i = 0; i < 3; i++)
        {
            double y = 6.6 + i * 5;

            var ring = new Ellipse
            {
                Width = 5.2, Height = 5.2,
                Fill = null, Stroke = Gold, StrokeThickness = 1.1,
            };
            Canvas.SetLeft(ring, 4.6);
            Canvas.SetTop(ring, y - 2.6);
            Root.Children.Add(ring);

            Ln(11.4, y - 1.2, 19, y - 1.2, Ink, 1.2);
            Ln(11.4, y + 1.4, 16.6, y + 1.4, Dim, 1.0);
        }
    }

    /// <summary>Rebuilding grading: the stack, with the restore arc the unisolate icon uses.</summary>
    private void DrawRegrade()
    {
        AddFace(Plate(15.5), PlateDk, EdgeDeep, 1.1, false);
        AddFace(Plate(11.5), TealFil, Edge, 1.2, false);
        P("M3.4,11.5 L10.5,7.9 L17.6,11.5", null, F("#77FFFFFF"), 1.2);

        // Round and back to where it started, which is what rebuilding is.
        P("M15.4,17.6 a4,4 0 1 1 1.3,3", null, Green, 1.7);
        P("M14.3,14.4 l1.1,3.1 l3,-1", null, Green, 1.5);
    }

    /// <summary>Zoom to the unresolved grading: a glass over a dashed red line.</summary>
    private void DrawZoomFail()
    {
        // The problem: a dashed run with a gap in it, which is how an unresolved stretch is drawn.
        var dashed = new Polyline
        {
            Stroke = Red, StrokeThickness = 1.8,
            StrokeDashArray = new DoubleCollection { 2, 1.4 },
        };
        foreach (var p in new[] { new Point(2.5, 17), new Point(8, 14.5), new Point(14, 16), new Point(21, 13) })
            dashed.Points.Add(p);
        Root.Children.Add(dashed);

        // And the glass over it.
        var glass = new Ellipse
        {
            Width = 11.6, Height = 11.6,
            Fill = Glass, Stroke = Ink, StrokeThickness = 1.6,
        };
        Canvas.SetLeft(glass, 4.2);
        Canvas.SetTop(glass, 2.4);
        Root.Children.Add(glass);

        Ln(14.2, 12.4, 19.4, 17.6, Ink, 2.2);
    }

    private void DrawChangeToCurrent()
    {
        AddFace(new[] { new Point(12, 13.5), new Point(20, 17), new Point(12, 20.5), new Point(4, 17) }, PlateMd, Edge, 1.1, false);
        Ln(12, 3, 12, 11.5, Accent, 2.0);
        P("M8.5,8.2 L12,11.8 L15.5,8.2", null, Accent, 2.0);
    }

    // Isolate: one layer bright, the rest faded away.
    private void DrawIsolate()
    {
        AddFace(Plate(15), null, F("#44C9CFD6"), 1.0, true);
        AddFace(Plate(11), null, F("#44C9CFD6"), 1.0, true);
        AddFace(Plate(7), AccentFil, Accent, 1.6, false);
    }

    // Unisolate: all layers restored + a green "restore" arc.
    private void DrawUnisolate()
    {
        DrawLayers(IsoTop, "");
        P("M14.2,17.9 a3.2,3.2 0 1 1 1,2.4", null, Green, 1.5);
        P("M13.4,15.4 l0.8,2.4 l2.3,-0.8", null, Green, 1.4);
    }

    // A smaller layer stack (lower-left) used by the action icons that carry a motif.
    private void DrawSmallStack()
    {
        const double cx = 8;
        Point[] Pl(double cy) => new[] { new Point(cx, cy - 2.4), new Point(cx + 5, cy), new Point(cx, cy + 2.4), new Point(cx - 5, cy) };
        AddFace(Pl(16), IsoLeft, Edge, 1.0, false);
        AddFace(Pl(13), IsoRight, Edge, 1.0, false);
        AddFace(Pl(10), IsoTop, Edge, 1.0, false);
    }

    // Motif in the upper-right corner for the layer-action icons.
    private void DrawActionMotif(string m)
    {
        const double cx = 17.0, cy = 8.0;
        switch (m)
        {
            case "snowflake":
                for (int i = 0; i < 3; i++)
                {
                    double a = i * Math.PI / 3;
                    Ln(cx - Math.Cos(a) * 3.6, cy - Math.Sin(a) * 3.6, cx + Math.Cos(a) * 3.6, cy + Math.Sin(a) * 3.6, Ice, 1.4);
                }
                break;
            case "bulbOff":
                Circ(cx, cy - 0.4, 2.5, Glass, Dim, 1.3);
                Ln(cx - 1.4, cy + 2.6, cx + 1.4, cy + 2.6, Dim, 1.2);
                Ln(cx - 1.0, cy + 3.8, cx + 1.0, cy + 3.8, Dim, 1.1);
                break;
            case "lockClosed": DrawMiniLock(cx, cy, true); break;
            case "lockOpen":   DrawMiniLock(cx, cy, false); break;
        }
    }

    private void DrawMiniLock(double cx, double cy, bool closed)
    {
        Brush c = closed ? LockGold : LockGray;
        if (closed) P($"M{cx - 2},{cy} v-1.5 a2,2 0 0 1 4,0 v1.5", null, c, 1.3);
        else        P($"M{cx - 2},{cy} v-1.5 a2,2 0 0 1 3.6,-0.9", null, c, 1.3);
        var body = new Rectangle { Width = 5.2, Height = 4.2, RadiusX = 0.8, RadiusY = 0.8, Stroke = c, StrokeThickness = 1.3, Fill = Glass };
        Canvas.SetLeft(body, cx - 2.6); Canvas.SetTop(body, cy);
        Root.Children.Add(body);
    }

    // ===================== state icons =====================
    private void DrawBulb(bool on)
    {
        Brush s = on ? GoldDeep : Dim;
        Circ(12, 10, 4.6, on ? GoldFil : Glass, s, 1.5);
        if (on)
        {
            P("M10.2,10.2 Q12,8.0 13.8,10.2", null, F("#FFF3CF"), 1.2);   // filament glint
            foreach (var a in new[] { -1.0, 0.0, 1.0 })
                Ln(12 + a * 3.4, 3.6 + Math.Abs(a) * 0.8, 12 + a * 4.2, 2.0 + Math.Abs(a) * 0.9, Gold, 1.3);
        }
        Ln(9.9, 15.4, 14.1, 15.4, s, 1.6);
        Ln(10.6, 17.1, 13.4, 17.1, s, 1.6);
    }

    private void DrawSun()
    {
        for (int i = 0; i < 8; i++)
        {
            double a = i * Math.PI / 4;
            Ln(12 + Math.Cos(a) * 5.2, 12 + Math.Sin(a) * 5.2,
               12 + Math.Cos(a) * 7.6, 12 + Math.Sin(a) * 7.6, Gold, 1.7);
        }
        Circ(12, 12, 3.7, GoldFil, GoldDeep, 1.4);
        P("M10.2,10.6 Q12,9.2 13.6,10.4", null, F("#88FFFFFF"), 1.1);
    }

    private void DrawSnowflake()
    {
        for (int i = 0; i < 3; i++)
        {
            double a = i * Math.PI / 3;
            double dx = Math.Cos(a), dy = Math.Sin(a);
            Ln(12 - dx * 7.4, 12 - dy * 7.4, 12 + dx * 7.4, 12 + dy * 7.4, Ice, 1.8);
            foreach (int sgn in new[] { -1, 1 })
            {
                double tx = 12 + dx * 7.4 * sgn, ty = 12 + dy * 7.4 * sgn;
                double bx = 12 + dx * 4.8 * sgn, by = 12 + dy * 4.8 * sgn;
                double px = -dy, py = dx;
                Ln(tx, ty, bx + px * 1.8, by + py * 1.8, Ice, 1.3);
                Ln(tx, ty, bx - px * 1.8, by - py * 1.8, Ice, 1.3);
            }
        }
        Circ(12, 12, 1.7, IceFil, White, 0.9);
    }

    private void DrawViewport(bool frozen)
    {
        P("M4,7 h15 a1.2,1.2 0 0 1 1.2,1.2 v8.6 a1.2,1.2 0 0 1 -1.2,1.2 h-15 a1.2,1.2 0 0 1 -1.2,-1.2 v-8.6 a1.2,1.2 0 0 1 1.2,-1.2 z",
          Glass, frozen ? Ice : Accent, 1.4);
        if (frozen)
        {
            for (int i = 0; i < 3; i++)
            {
                double a = i * Math.PI / 3;
                Ln(12 - Math.Cos(a) * 3.4, 12.5 - Math.Sin(a) * 3.4, 12 + Math.Cos(a) * 3.4, 12.5 + Math.Sin(a) * 3.4, Ice, 1.2);
            }
        }
        else
        {
            Circ(12, 12.5, 1.6, GoldFil, Gold, 1.1);
            for (int i = 0; i < 8; i++)
            {
                double a = i * Math.PI / 4;
                Ln(12 + Math.Cos(a) * 2.4, 12.5 + Math.Sin(a) * 2.4, 12 + Math.Cos(a) * 3.4, 12.5 + Math.Sin(a) * 3.4, Gold, 1.1);
            }
        }
    }

    private void DrawLock(bool closed)
    {
        Brush c = closed ? LockGold : LockGray;
        Brush body = closed ? G("#FFC08A", "#E88235") : G("#D3DAE3", "#A5AFBC");
        if (closed) P("M9,11 v-2.4 a3,3 0 0 1 6,0 v2.4", null, c, 1.9);
        else        P("M9.2,11 v-2.6 a3,3 0 0 1 5.8,-0.8", null, c, 1.9);
        P("M7.2,11 h9.6 a1.1,1.1 0 0 1 1.1,1.1 v5.6 a1.1,1.1 0 0 1 -1.1,1.1 h-9.6 a1.1,1.1 0 0 1 -1.1,-1.1 v-5.6 a1.1,1.1 0 0 1 1.1,-1.1 z",
          body, closed ? F("#C56B22") : F("#8A94A2"), 1.3);
        Circ(12, 14.1, 1.25, F("#4A3016"), null, 0);
        Ln(12, 14.8, 12, 16.6, F("#4A3016"), 1.5);
    }

    private void DrawPrinter(bool on)
    {
        Brush ink = on ? EdgeDeep : Dim;
        Brush shell = on ? G("#8E9AA8", "#5F6A78") : G("#5A616B", "#454B54");
        P("M8,4 h8 v4 h-8 z", PaperFil, ink, 1.3);
        P("M4.6,8.6 h14.8 a1.2,1.2 0 0 1 1.2,1.2 v4.8 a1.2,1.2 0 0 1 -1.2,1.2 h-2.4 v-2.4 h-10 v2.4 h-2.4 a1.2,1.2 0 0 1 -1.2,-1.2 v-4.8 a1.2,1.2 0 0 1 1.2,-1.2 z",
          shell, ink, 1.2);
        P("M7.6,13.6 h8.8 v6 h-8.8 z", PaperFil, ink, 1.3);
        Ln(9.2, 16, 14.8, 16, EdgeDeep, 0.9);
        Ln(9.2, 17.8, 13.2, 17.8, EdgeDeep, 0.9);
        AddDot(new Point(17.6, 11), on ? Gold : Dim, 2.2);
        if (!on) Ln(5.0, 5.0, 19.0, 19.0, Red, 2.0);
    }

    // ===================== drawing tools =====================
    /// <summary>Grip square used to terminate drawing-tool icons.</summary>
    private void DrawNode(double x, double y)
    {
        const double s = 3.8;
        var r = new Rectangle { Width = s, Height = s, Stroke = White, StrokeThickness = 0.9, Fill = GoldFil };
        Canvas.SetLeft(r, x - s / 2); Canvas.SetTop(r, y - s / 2);
        Root.Children.Add(r);
    }

    private void DrawLineIcon()
    {
        Ln(5, 18.5, 19, 5.5, AccentDeep, 3.2);   // shadow pass for weight
        Ln(5, 18.5, 19, 5.5, Accent, 2.0);
        DrawNode(5, 18.5); DrawNode(19, 5.5);
    }

    private void DrawPolyline(bool threeD)
    {
        var pts = threeD
            ? new[] { new Point(4, 15), new Point(9, 7.5), new Point(14.5, 13), new Point(20, 5) }
            : new[] { new Point(4, 16.5), new Point(9, 8.5), new Point(14.5, 14.5), new Point(20, 6) };

        var shadow = new Polyline { Stroke = AccentDeep, StrokeThickness = 3.4, StrokeLineJoin = PenLineJoin.Round };
        var pl = new Polyline { Stroke = Accent, StrokeThickness = 2.0, StrokeLineJoin = PenLineJoin.Round };
        foreach (var p in pts) { shadow.Points.Add(p); pl.Points.Add(p); }
        Root.Children.Add(shadow);
        Root.Children.Add(pl);
        foreach (var p in pts) DrawNode(p.X, p.Y);

        if (threeD)
        {
            // axis tripod marks it as 3D
            Ln(4.5, 21.5, 4.5, 17.2, F("#5FD37E"), 1.8);   // Z
            Ln(4.5, 21.5, 9, 22.6, F("#F0655A"), 1.8);     // X
            Ln(4.5, 21.5, 1.4, 19.2, F("#5AA2F5"), 1.8);   // Y
        }
    }

    private void DrawPolygonIcon()
    {
        var poly = new Polygon { Stroke = Teal, StrokeThickness = 1.8, StrokeLineJoin = PenLineJoin.Round, Fill = TealFil };
        for (int i = 0; i < 6; i++)
        {
            double a = Math.PI / 6 + i * Math.PI / 3;
            poly.Points.Add(new Point(12 + 8.2 * Math.Cos(a), 12 + 8.2 * Math.Sin(a)));
        }
        Root.Children.Add(poly);
        // top highlight for a bit of dimension
        P("M5.0,9.4 L12,5.3 L19,9.4", null, F("#66FFFFFF"), 1.4);
    }

    private void DrawArcIcon()
    {
        P("M4,17.5 A11,11 0 0 1 20,8.5", null, AccentDeep, 3.4);
        P("M4,17.5 A11,11 0 0 1 20,8.5", null, Accent, 2.0);
        DrawNode(4, 17.5); DrawNode(20, 8.5);
    }

    private void DrawCircleIcon()
    {
        Circ(12, 12, 7.6, AccentSoft, AccentDeep, 3.4);
        Circ(12, 12, 7.6, null, Accent, 2.0);
        AddDot(new Point(12, 12), Gold, 3.2);
    }

    private void DrawRectangleIcon()
    {
        var back = new Rectangle { Width = 15.5, Height = 11.5, Stroke = AccentDeep, StrokeThickness = 3.4, Fill = AccentSoft };
        Canvas.SetLeft(back, 4.3); Canvas.SetTop(back, 6.3);
        Root.Children.Add(back);
        var r = new Rectangle { Width = 15.5, Height = 11.5, Stroke = Accent, StrokeThickness = 2.0 };
        Canvas.SetLeft(r, 4.3); Canvas.SetTop(r, 6.3);
        Root.Children.Add(r);
        DrawNode(4.3, 6.3); DrawNode(19.8, 17.8);
    }

    private void DrawEllipseIcon()
    {
        var back = new Ellipse { Width = 17, Height = 11, Stroke = AccentDeep, StrokeThickness = 3.4, Fill = AccentSoft };
        Canvas.SetLeft(back, 3.5); Canvas.SetTop(back, 6.5);
        Root.Children.Add(back);
        var e = new Ellipse { Width = 17, Height = 11, Stroke = Accent, StrokeThickness = 2.0 };
        Canvas.SetLeft(e, 3.5); Canvas.SetTop(e, 6.5);
        Root.Children.Add(e);
        DrawNode(3.5, 12); DrawNode(20.5, 12);
    }

    private void DrawRevCloud()
    {
        const string path = "M5,14.5 a2.6,2.6 0 0 1 0.3,-4.4 a3,3 0 0 1 4.5,-2.3 a3,3 0 0 1 4.6,-0.2 a3,3 0 0 1 4.5,2.5 a2.6,2.6 0 0 1 0.2,4.4 a3,3 0 0 1 -4,2.5 a3,3 0 0 1 -4.7,0.2 a3,3 0 0 1 -4.4,-1.9 z";
        P(path, GoldFil, GoldDeep, 2.6);
        P(path, null, Gold, 1.5);
    }

    // ===================== 3D modelling =====================
    /// <summary>Radial gradient — gives spheres and round solids a lit look.</summary>
    private static RadialGradientBrush RG(string inner, string outer, double ox = 0.35, double oy = 0.30)
    {
        var b = new RadialGradientBrush
        {
            GradientOrigin = new Point(ox, oy),
            Center = new Point(0.5, 0.5),
            RadiusX = 0.65, RadiusY = 0.65
        };
        b.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString(inner)!, 0));
        b.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString(outer)!, 1));
        b.Freeze();
        return b;
    }

    private static readonly Brush SolidTop   = G("#9AD0FF", "#6FB0F5");
    private static readonly Brush SolidLeft  = G("#2C558F", "#1D3B66");
    private static readonly Brush SolidRight = G("#5A8FD8", "#3B65A6");
    private static readonly Brush SolidEdge  = F("#16304F");

    /// <summary>An isometric box centred at (cx,cy). <paramref name="s"/> is the half-height.</summary>
    private void IsoBox(double cx, double cy, double s, Brush? top = null, Brush? left = null, Brush? right = null, double th = 1.1)
    {
        double w = s * 0.87, hh = s * 0.5;
        Point T = new(cx, cy - s), UR = new(cx + w, cy - hh), LR = new(cx + w, cy + hh),
              B = new(cx, cy + s), LL = new(cx - w, cy + hh), UL = new(cx - w, cy - hh), C = new(cx, cy);
        AddFace(new[] { UL, T, UR, C }, top ?? SolidTop, SolidEdge, th, false);
        AddFace(new[] { UR, LR, B, C }, right ?? SolidRight, SolidEdge, th, false);
        AddFace(new[] { B, LL, UL, C }, left ?? SolidLeft, SolidEdge, th, false);
    }

    private void IsoSphere(double cx, double cy, double r)
    {
        var e = new Ellipse { Width = r * 2, Height = r * 2, Fill = RG("#BEE0FF", "#26538C"), Stroke = SolidEdge, StrokeThickness = 1.1 };
        Canvas.SetLeft(e, cx - r); Canvas.SetTop(e, cy - r);
        Root.Children.Add(e);
        // specular glint
        var g = new Ellipse { Width = r * 0.5, Height = r * 0.36, Fill = F("#99FFFFFF") };
        Canvas.SetLeft(g, cx - r * 0.62); Canvas.SetTop(g, cy - r * 0.66);
        Root.Children.Add(g);
    }

    private void IsoCylinder(double cx, double cy, double rx, double h)
    {
        double ry = rx * 0.42;
        // body
        P($"M{cx - rx},{cy - h / 2} v{h} a{rx},{ry} 0 0 0 {rx * 2},0 v-{h} z", G("#5F94DC", "#2B4E82"), SolidEdge, 1.1);
        // top cap
        var top = new Ellipse { Width = rx * 2, Height = ry * 2, Fill = SolidTop, Stroke = SolidEdge, StrokeThickness = 1.1 };
        Canvas.SetLeft(top, cx - rx); Canvas.SetTop(top, cy - h / 2 - ry);
        Root.Children.Add(top);
        Ln(cx - rx * 0.55, cy - h / 2 + ry * 1.2, cx - rx * 0.55, cy + h / 2 - ry * 0.2, F("#55FFFFFF"), 1.2);
    }

    private void IsoCone(double cx, double cy, double rx, double h)
    {
        double ry = rx * 0.42;
        P($"M{cx},{cy - h} L{cx + rx},{cy} a{rx},{ry} 0 0 1 -{rx * 2},0 z", G("#79A9E8", "#254A80"), SolidEdge, 1.1);
        var b = new Ellipse { Width = rx * 2, Height = ry * 2, Fill = G("#3E6BA8", "#1F3C68"), Stroke = SolidEdge, StrokeThickness = 1.0 };
        Canvas.SetLeft(b, cx - rx); Canvas.SetTop(b, cy - ry);
        Root.Children.Add(b);
        P($"M{cx},{cy - h} L{cx - rx * 0.45},{cy - ry * 0.2}", null, F("#66FFFFFF"), 1.1);
    }

    private void IsoTorus(double cx, double cy, double rx)
    {
        double ry = rx * 0.5;
        var outer = new Ellipse { Width = rx * 2, Height = ry * 2, Fill = G("#6FA6E8", "#28497D"), Stroke = SolidEdge, StrokeThickness = 1.1 };
        Canvas.SetLeft(outer, cx - rx); Canvas.SetTop(outer, cy - ry);
        Root.Children.Add(outer);
        var inner = new Ellipse { Width = rx * 0.9, Height = ry * 0.8, Fill = F("#FF2B3039"), Stroke = SolidEdge, StrokeThickness = 1.0 };
        Canvas.SetLeft(inner, cx - rx * 0.45); Canvas.SetTop(inner, cy - ry * 0.4);
        Root.Children.Add(inner);
        P($"M{cx - rx * 0.8},{cy - ry * 0.45} a{rx * 0.8},{ry * 0.7} 0 0 1 {rx * 1.1},-{ry * 0.25}", null, F("#77FFFFFF"), 1.2);
    }

    private void IsoWedge(double cx, double cy, double s)
    {
        double w = s * 0.87, hh = s * 0.5;
        Point T = new(cx - w, cy - s), UR = new(cx + w, cy - hh), B = new(cx, cy + s),
              LL = new(cx - w, cy + hh), C = new(cx, cy);
        AddFace(new[] { T, UR, C }, SolidTop, SolidEdge, 1.1, false);
        AddFace(new[] { UR, B, C }, SolidRight, SolidEdge, 1.1, false);
        AddFace(new[] { T, C, B, LL }, SolidLeft, SolidEdge, 1.1, false);
    }

    private void IsoPyramid(double cx, double cy, double s)
    {
        double w = s * 0.95, hh = s * 0.5;
        Point Apex = new(cx, cy - s * 1.15), L = new(cx - w, cy + hh * 0.4),
              Fr = new(cx, cy + s * 0.9), R = new(cx + w, cy + hh * 0.4);
        AddFace(new[] { Apex, L, Fr }, G("#4C7CBE", "#264C82"), SolidEdge, 1.1, false);
        AddFace(new[] { Apex, Fr, R }, G("#7FB1EC", "#3B6BAC"), SolidEdge, 1.1, false);
    }

    private void Draw3D(string kind)
    {
        switch (kind)
        {
            // ---- primitives ----
            case "Box3D": IsoBox(12, 12, 8); break;
            case "Sphere3D": IsoSphere(12, 12, 8); break;
            case "Cylinder3D": IsoCylinder(12, 13, 6.5, 10); break;
            case "Cone3D": IsoCone(12, 18, 7, 15); break;
            case "Torus3D": IsoTorus(12, 12, 9); break;
            case "Wedge3D": IsoWedge(12, 12, 8); break;
            case "Pyramid3D": IsoPyramid(12, 12, 8); break;
            case "Plane3D":
                AddFace(new[] { new Point(3, 12), new Point(12, 6.5), new Point(21, 12), new Point(12, 17.5) },
                        G("#7FB1EC", "#3B6BAC"), SolidEdge, 1.2, false);
                Ln(7.5, 9.2, 16.5, 14.8, F("#55FFFFFF"), 0.9);
                Ln(16.5, 9.2, 7.5, 14.8, F("#55FFFFFF"), 0.9);
                break;

            // ---- create ----
            case "Extrude3D":
                AddFace(new[] { new Point(3.5, 19), new Point(11, 15), new Point(18.5, 19), new Point(11, 23) },
                        G("#4C7CBE", "#264C82"), SolidEdge, 1.1, false);
                IsoBox(11, 12, 5.2);
                Ln(21, 14, 21, 5, Gold, 2.0);
                P("M18.4,7.6 L21,4.8 L23.6,7.6", null, Gold, 1.9);
                break;
            case "Revolve3D":
                Ln(12, 2.5, 12, 21.5, Gold, 1.6);
                P("M14,6 h5 v12 h-5 z", G("#6FA6E8", "#28497D"), SolidEdge, 1.2);
                P("M9.5,7.5 a6,3.4 0 1 0 5,-1.2", null, Accent, 1.8);
                P("M7.4,5.1 L9.2,7.9 L6.4,9.2", null, Accent, 1.6);
                break;
            case "Sweep3D":
                P("M3,19 q4,-13 9,-8 q5,5 9,-6", null, Gold, 1.9);
                IsoBox(4.5, 18.5, 3.4);
                IsoBox(20, 6, 3.4);
                break;
            case "Loft3D":
                AddFace(new[] { new Point(3, 18), new Point(8.5, 15), new Point(14, 18), new Point(8.5, 21) }, G("#4C7CBE", "#264C82"), SolidEdge, 1.1, false);
                AddFace(new[] { new Point(11, 7), new Point(15.5, 4.6), new Point(20, 7), new Point(15.5, 9.4) }, SolidTop, SolidEdge, 1.1, false);
                Ln(3, 18, 11, 7, Gold, 1.3); Ln(14, 18, 20, 7, Gold, 1.3);
                Ln(8.5, 21, 15.5, 9.4, F("#66FFFFFF"), 1.0);
                break;

            // ---- boolean ----
            case "Union3D":
                IsoBox(9, 13, 6.2, G("#7FD59A", "#4CA96E"), G("#2E6B45", "#1E4A2F"), G("#5CB57E", "#38804F"));
                IsoBox(15.5, 10, 6.2, G("#7FD59A", "#4CA96E"), G("#2E6B45", "#1E4A2F"), G("#5CB57E", "#38804F"));
                break;
            case "Subtract3D":
                IsoBox(10, 12.5, 7);
                IsoBox(17, 8.5, 4.6, G("#FF9184", "#D24736"), G("#7E2419", "#5C1A12"), G("#C9584A", "#95382C"));
                Ln(4, 20, 20, 4, Red, 1.6);
                break;
            case "Intersect3D":
                IsoBox(8.5, 13, 5.6, Glass, Glass, Glass, 1.0);
                IsoBox(15.5, 10.5, 5.6, Glass, Glass, Glass, 1.0);
                IsoBox(12, 11.8, 3.4, SolidTop, SolidLeft, SolidRight);
                break;

            // ---- edit ----
            case "FilletEdge":
                IsoBox(12, 13, 7.5);
                P("M4.5,8.5 a7,7 0 0 1 7.5,-3.6", null, Gold, 2.2);
                break;
            case "ChamferEdge":
                IsoBox(12, 13, 7.5);
                Ln(5, 8.2, 12, 4.6, Gold, 2.2);
                break;
            case "Slice3D":
                IsoBox(12, 13, 7.5);
                Ln(2, 16, 22, 6, Red, 2.0);
                P("M2,16 L22,6", null, Red, 2.0);
                break;
            case "Shell3D":
                IsoBox(12, 13, 7.5);
                AddFace(new[] { new Point(12, 8.2), new Point(17.5, 11.4), new Point(12, 14.6), new Point(6.5, 11.4) },
                        F("#FF20242B"), Gold, 1.4, false);
                break;
            case "Taper3D":
                AddFace(new[] { new Point(5, 19), new Point(12, 15.4), new Point(19, 19), new Point(12, 22.6) }, SolidLeft, SolidEdge, 1.1, false);
                AddFace(new[] { new Point(8.5, 6), new Point(12, 4.2), new Point(15.5, 6), new Point(12, 7.8) }, SolidTop, SolidEdge, 1.1, false);
                AddFace(new[] { new Point(5, 19), new Point(8.5, 6), new Point(12, 7.8), new Point(12, 22.6) }, SolidLeft, SolidEdge, 1.0, false);
                AddFace(new[] { new Point(12, 22.6), new Point(12, 7.8), new Point(15.5, 6), new Point(19, 19) }, SolidRight, SolidEdge, 1.0, false);
                break;

            // ---- mesh ----
            case "ToMesh":
                IsoBox(8, 13, 6);
                for (int i = 0; i <= 3; i++)
                {
                    Ln(14 + i * 2.4, 8 + i * 1.4, 14 + i * 2.4, 16 + i * 1.4, Teal, 1.0);
                    Ln(14, 8 + i * 2.0, 21.2, 8 + i * 2.0 + 4.2, Teal, 1.0);
                }
                break;
            case "SmoothMesh":
                P("M3,17 q4,-11 9,-6 q5,5 9,-5", null, Teal, 2.2);
                P("M3,21 l4.5,-6 l4.5,3 l4.5,-6 l4.5,3", null, Dim, 1.6);
                break;
            case "ReduceMesh":
                AddFace(new[] { new Point(3, 12), new Point(9, 5), new Point(15, 12), new Point(9, 19) }, Glass, Teal, 1.2, false);
                Ln(3, 12, 15, 12, Teal, 0.9); Ln(9, 5, 9, 19, Teal, 0.9);
                AddFace(new[] { new Point(15.5, 12), new Point(19, 8), new Point(22.5, 12), new Point(19, 16) }, TealFil, Teal, 1.3, false);
                break;
            case "Subdivide":
                AddFace(new[] { new Point(3.5, 12), new Point(12, 5), new Point(20.5, 12), new Point(12, 19) }, Glass, Teal, 1.3, false);
                Ln(3.5, 12, 20.5, 12, Teal, 1.0); Ln(12, 5, 12, 19, Teal, 1.0);
                Ln(7.75, 8.5, 16.25, 15.5, Teal, 0.8); Ln(16.25, 8.5, 7.75, 15.5, Teal, 0.8);
                break;

            // A faceted lid lifting off, dropping onto contoured ground below.
            case "MeshToSurface":
                AddFace(new[] { new Point(3.5, 8.5), new Point(12, 3.5), new Point(20.5, 8.5), new Point(12, 13.5) }, Glass, Teal, 1.2, false);
                Ln(3.5, 8.5, 20.5, 8.5, Teal, 0.8); Ln(12, 3.5, 12, 13.5, Teal, 0.8);
                Ln(12, 14.8, 12, 17.4, Gold, 1.6);
                P("M9.6,16.4 L12,19 L14.4,16.4", null, Gold, 1.6);
                P("M2.5,21.5 q4.5,-3.4 9.5,-0.6 q5,2.8 9.5,-1.2", null, Green, 1.8);
                break;

            // Two halves pulled together, the seam pinned by welds.
            case "MeshWeld":
                AddFace(new[] { new Point(3, 7), new Point(10.5, 4), new Point(10.5, 17), new Point(3, 20) }, Glass, Teal, 1.2, false);
                AddFace(new[] { new Point(21, 7), new Point(13.5, 4), new Point(13.5, 17), new Point(21, 20) }, Glass, Teal, 1.2, false);
                Circ(12, 7.5, 1.7, GoldFil, Gold, 1.1);
                Circ(12, 12, 1.7, GoldFil, Gold, 1.1);
                Circ(12, 16.5, 1.7, GoldFil, Gold, 1.1);
                break;

            // A face with its normal turned around.
            case "MeshFlip":
                AddFace(new[] { new Point(4, 14), new Point(11, 8.5), new Point(20, 12), new Point(13, 18) }, Glass, Teal, 1.3, false);
                Ln(12, 13, 12, 6.5, Gold, 1.7);
                P("M9.6,8.6 L12,6 L14.4,8.6", GoldFil, Gold, 1.4);
                P("M17.5,19.5 a5,5 0 1 0 -4.6,-6.6", null, Red, 1.6);
                P("M15.4,11.4 L12.9,12.9 L14.6,15.3", null, Red, 1.5);
                break;

            // Mesh with a tally beside it.
            case "MeshInfo":
                AddFace(new[] { new Point(2.5, 12), new Point(9, 6), new Point(15.5, 12), new Point(9, 18) }, Glass, Teal, 1.2, false);
                Ln(2.5, 12, 15.5, 12, Teal, 0.9); Ln(9, 6, 9, 18, Teal, 0.9);
                Circ(18, 8.5, 4.2, GoldFil, GoldDeep, 1.3);
                Ln(18, 7.2, 18, 10.6, F("#FF20242B"), 1.5);
                Ln(18, 5.9, 18, 5.95, F("#FF20242B"), 1.5);
                Ln(15.5, 15.5, 21.5, 15.5, Dim, 1.4);
                Ln(15.5, 18.5, 20, 18.5, Dim, 1.4);
                break;

            // ---- display ----
            case "Wireframe":
                IsoBox(12, 12, 8, Glass, Glass, Glass, 1.3);
                Ln(3.5, 8, 12, 12, Accent, 1.0); Ln(20.5, 8, 12, 12, Accent, 1.0); Ln(12, 20, 12, 12, Accent, 1.0);
                break;
            case "Shaded": IsoBox(12, 12, 8); break;
            case "XRay":
                IsoBox(12, 12, 8, G("#553B82F6", "#333B82F6"), G("#553B82F6", "#333B82F6"), G("#553B82F6", "#333B82F6"), 1.2);
                Ln(3.5, 8, 12, 12, F("#88FFFFFF"), 0.9);
                Ln(20.5, 8, 12, 12, F("#88FFFFFF"), 0.9);
                Ln(12, 20, 12, 12, F("#88FFFFFF"), 0.9);
                break;
            case "Material":
                IsoSphere(11, 12, 7.5);
                Circ(19, 5.5, 3.4, GoldFil, GoldDeep, 1.2);
                break;

            // ---- transform gizmos ----
            case "Move3D":
                Ln(12, 12, 12, 3.5, F("#5FD37E"), 2.0); P("M9.8,6 L12,3.2 L14.2,6", null, F("#5FD37E"), 1.8);
                Ln(12, 12, 21, 16.5, F("#F0655A"), 2.0); P("M18.4,17.4 L21.6,16.8 L20.2,13.9", null, F("#F0655A"), 1.8);
                Ln(12, 12, 3, 16.5, F("#5AA2F5"), 2.0); P("M5.6,17.4 L2.4,16.8 L3.8,13.9", null, F("#5AA2F5"), 1.8);
                AddDot(new Point(12, 12), White, 3.2);
                break;
            case "Rotate3D":
                P("M3.5,12 a8.5,8.5 0 0 1 17,0 a8.5,8.5 0 0 1 -17,0", null, F("#5AA2F5"), 1.6);
                P("M12,3.5 a4,8.5 0 0 1 0,17 a4,8.5 0 0 1 0,-17", null, F("#5FD37E"), 1.6);
                P("M3.5,12 a8.5,4 0 0 1 17,0", null, F("#F0655A"), 1.8);
                AddDot(new Point(12, 12), White, 2.8);
                break;
            case "Scale3D":
                Ln(12, 12, 12, 5, F("#5FD37E"), 1.9);
                Ln(12, 12, 19.5, 16, F("#F0655A"), 1.9);
                Ln(12, 12, 4.5, 16, F("#5AA2F5"), 1.9);
                foreach (var (px, py, br) in new[] { (12.0, 4.0, F("#5FD37E")), (20.4, 16.5, F("#F0655A")), (3.6, 16.5, F("#5AA2F5")) })
                {
                    var r2 = new Rectangle { Width = 4.4, Height = 4.4, Fill = br, Stroke = White, StrokeThickness = 0.8 };
                    Canvas.SetLeft(r2, px - 2.2); Canvas.SetTop(r2, py - 2.2);
                    Root.Children.Add(r2);
                }
                AddDot(new Point(12, 12), White, 2.8);
                break;
        }
    }

    // ===================== civil design: grading =====================
    private static readonly Brush EarthFil = G("#C79A5E", "#8A6533");
    private static readonly Brush WaterFil = G("#7FD0F5", "#2E8FC4");
    private static readonly Brush AsphaltFil = G("#6B737E", "#464C55");

    /// <summary>Cut/fill wedge with slope ticks — the grading motif.</summary>
    private void DrawSlopeWedge()
    {
        AddFace(new[] { new Point(2.5, 20.5), new Point(21.5, 20.5), new Point(21.5, 6) }, EarthFil, F("#6E4E24"), 1.3, false);
        // slope ticks along the hypotenuse
        for (int i = 1; i <= 4; i++)
        {
            double t = i / 5.0;
            double x = 2.5 + (21.5 - 2.5) * t, y = 20.5 - (20.5 - 6) * t;
            Ln(x, y, x, y + 3.2, Gold, 1.3);
        }
        Ln(2.5, 20.5, 21.5, 6, Gold, 1.7);
    }

    private void DrawFeatureLine() => DrawDesignLine(Teal, null);

    /// <summary>
    /// A design line: a 3D breakline with an elevation flag at each vertex, drawn in
    /// its discipline's colour with that discipline's code badged in the corner.
    /// </summary>
    private void DrawDesignLine(Brush accent, string? code)
    {
        // Lift the line when a badge is present so the two never collide.
        double lift = code == null ? 0 : 1.5;
        var pts = new[] { new Point(3, 17 - lift), new Point(9, 10 - lift),
                          new Point(15, 14 - lift), new Point(21, 6 - lift) };

        // Deeper under-stroke gives the breakline a bit of thickness.
        var under = new Polyline { Stroke = Dim, StrokeThickness = 3.4, StrokeLineJoin = PenLineJoin.Round,
                                   Opacity = 0.45 };
        foreach (var p in pts) under.Points.Add(p);
        Root.Children.Add(under);

        var pl = new Polyline { Stroke = accent, StrokeThickness = 2.1, StrokeLineJoin = PenLineJoin.Round };
        foreach (var p in pts) pl.Points.Add(p);
        Root.Children.Add(pl);

        foreach (var p in pts)
        {
            // elevation flag at each vertex
            Ln(p.X, p.Y, p.X, p.Y - 3.4, Gold, 1.2);
            AddDot(new Point(p.X, p.Y - 4.0), Gold, 2.6);
        }

        if (code == null) return;

        // Discipline code, bottom-left, on a dark plate so it reads over the line work.
        var plate = new Border
        {
            Background = F("#CC1B1E22"),
            BorderBrush = accent,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(2.5),
            Padding = new Thickness(code.Length > 1 ? 1.5 : 2.5, 0, code.Length > 1 ? 1.5 : 2.5, 0.5),
            Child = new TextBlock
            {
                Text = code,
                FontSize = 7.5,
                FontWeight = FontWeights.Bold,
                Foreground = accent,
            }
        };
        Canvas.SetLeft(plate, 1.5);
        Canvas.SetTop(plate, 15.5);
        Root.Children.Add(plate);
    }

    private void DrawDaylight()
    {
        // proposed pad meeting existing ground
        P("M2.5,20 h8 l7,-7", null, Accent, 2.1);
        P("M2.5,15.5 q6,3 9,0 q4,-4 10,-1.5", null, EarthFil is SolidColorBrush ? Gold : F("#C79A5E"), 1.7);
        AddDot(new Point(17.5, 13), Green, 3.4);
    }

    private void DrawSlopeArrow()
    {
        Ln(4, 6, 18, 18, Accent, 2.4);
        P("M13.6,18.4 L18.6,18.6 L18.4,13.6", null, Accent, 2.2);
        var t = new TextBlock { Text = "%", FontSize = 8, Foreground = Gold, FontWeight = FontWeights.Bold };
        Canvas.SetLeft(t, 3.5); Canvas.SetTop(t, 12.5);
        Root.Children.Add(t);
    }

    private void DrawPond()
    {
        P("M3,13 q3,-5 9,-5 q9,0 9,6 q0,6 -9,6 q-9,0 -9,-7 z", WaterFil, F("#1E6E9C"), 1.4);
        P("M6.5,12.5 q3,-2.5 6,-1.5", null, F("#88FFFFFF"), 1.2);
        Ln(3.5, 17.5, 20.5, 17.5, F("#1E6E9C"), 1.0);
    }

    private void DrawPadGrade()
    {
        AddFace(new[] { new Point(4, 14), new Point(12, 9.5), new Point(20, 14), new Point(12, 18.5) }, AsphaltFil, EdgeDeep, 1.3, false);
        P("M4,14 L12,9.5 L20,14", null, F("#66FFFFFF"), 1.1);
        var t = new TextBlock { Text = "FF", FontSize = 7.5, Foreground = Gold, FontWeight = FontWeights.Bold };
        Canvas.SetLeft(t, 8.5); Canvas.SetTop(t, 2.5);
        Root.Children.Add(t);
        Ln(12, 8.8, 12, 5.2, Gold, 1.3);
    }

    /// <summary>
    /// A region drawn round a piece of ground, with the cut and the fill inside it.
    ///
    /// In plan, where the other two earthwork icons are a section and a sheet: what this command
    /// asks for is an area, and the ring is the thing you hand it.
    /// </summary>
    private void DrawQuickQuantities()
    {
        var ring = new[]
        {
            new Point(3.5, 5), new Point(15, 3.5), new Point(20.5, 10.5),
            new Point(12.5, 20.5), new Point(4.5, 16),
        };

        AddFace(ring, Glass, Accent, 1.7, false);

        // What is inside it: ground coming off, and ground going on.
        AddFace(new[] { new Point(5.6, 7), new Point(12.6, 6.4), new Point(8.8, 12.6) },
                RedFil, Red, 1.0, false);
        AddFace(new[] { new Point(13.6, 9.4), new Point(18.2, 11.6), new Point(12.2, 17.6) },
                GreenFil, Green, 1.0, false);

        // The corners the answer was measured between.
        foreach (var p in ring) AddDot(p, GoldFil, 2.1);
    }

    /// <summary>
    /// Regions kept: one outline with its figures lettered on it, and another behind it.
    ///
    /// Quick Quantities draws the question — a ring with ground coming off and going on inside it.
    /// This draws the answer kept: the same gold corners, a plate of figures sitting on the ground
    /// they were measured over, and a second region behind to say there is more than one of them.
    /// </summary>
    private void DrawQuantityRegions()
    {
        // The one behind, dashed, because it is another of these rather than part of this one.
        AddFace(new[]
        {
            new Point(10.5, 2.5), new Point(21, 3.8), new Point(21, 10.2), new Point(12.5, 9),
        }, Glass, EdgeDeep, 1.0, true);

        var ring = new[]
        {
            new Point(2.5, 7.8), new Point(14.2, 5.6), new Point(21.4, 13),
            new Point(13.6, 21.2), new Point(4, 17.8),
        };

        AddFace(ring, Glass, Gold, 1.7, false);

        // The figures, lettered on the ground they came off.
        Rect(6.4, 10.4, 11.4, 7.2, PaperFil, EdgeDeep, 1.1);
        Ln(8.1, 12.9, 16.1, 12.9, Dim, 1.2);
        Ln(8.1, 15.3, 13.4, 15.3, Dim, 1.2);

        // The corners the answer was measured between.
        foreach (var p in ring) AddDot(p, GoldFil, 2.1);
    }

    /// <summary>
    /// The analysis setup: a surface banded, with the dial that decides where the bands fall.
    ///
    /// Green through red up the bands, which is the convention every slope map in this trade uses
    /// and the thing a legend is read by before it is read at all.
    /// </summary>
    private void DrawColorAnalysis()
    {
        // The ground, in bands.
        AddFace(new[] { new Point(2.6, 19.4), new Point(21.4, 19.4), new Point(21.4, 16.2),
                        new Point(2.6, 16.2) }, GreenFil, EdgeDeep, 1.0, false);
        AddFace(new[] { new Point(2.6, 16.2), new Point(21.4, 16.2), new Point(21.4, 13),
                        new Point(2.6, 13) }, GoldFil, EdgeDeep, 1.0, false);
        AddFace(new[] { new Point(2.6, 13), new Point(21.4, 13), new Point(21.4, 9.8),
                        new Point(2.6, 9.8) }, RedFil, EdgeDeep, 1.0, false);

        // Where the boundaries are set.
        Ln(5.4, 7.6, 18.6, 7.6, EdgeDeep, 1.3);
        AddDot(new Point(8.4, 7.6), AccentFil, 4.2);
        AddDot(new Point(15.4, 7.6), GoldFil, 4.2);
        Ln(5.4, 4.2, 18.6, 4.2, Dim, 1.2);
    }

    /// <summary>
    /// The depth grid: cells over the ground, a plus where it fills and a minus where it cuts.
    ///
    /// Red cut and blue fill, which is what the spec asks for by default and what a grading plan
    /// has always been marked up in.
    /// </summary>
    private void DrawDepthGridIcon()
    {
        for (int i = 0; i < 3; i++)
            for (int j = 0; j < 3; j++)
            {
                double x = 3.4 + i * 5.8, y = 3.4 + j * 5.8;
                bool cut = i + j < 2;

                AddFace(new[]
                {
                    new Point(x, y), new Point(x + 5.4, y),
                    new Point(x + 5.4, y + 5.4), new Point(x, y + 5.4),
                }, cut ? RedFil : AccentFil, EdgeDeep, 0.9, false);

                // A minus where it is cut and a plus where it is filled.
                Ln(x + 1.5, y + 2.7, x + 3.9, y + 2.7, White, 1.3);
                if (!cut) Ln(x + 2.7, y + 1.5, x + 2.7, y + 3.9, White, 1.3);
            }
    }

    /// <summary>A legend: a chip against a line of writing, three rows of it.</summary>
    private void DrawAnalysisLegend()
    {
        Rect(2.6, 3.4, 18.8, 17.2, Glass, EdgeDeep, 1.2);

        Brush[] chips = { GreenFil, GoldFil, RedFil };

        for (int i = 0; i < 3; i++)
        {
            double y = 6.6 + i * 4.6;

            Rect(4.4, y - 1.6, 4.2, 3.2, chips[i], EdgeDeep, 1.0);
            Ln(10.2, y, 19, y, Dim, 1.3);
        }
    }

    /// <summary>
    /// What the earth does once it has been moved: the cut heaped loose, the fill pressed down.
    ///
    /// Red for what comes out and green for what goes in, the same way round as every other
    /// earthwork icon in this set. The arrows are the point of it: one yard out of the ground is
    /// more than a yard in the truck, and one yard of compacted fill is less than the yard it was
    /// borrowed as.
    /// </summary>
    private void DrawShrinkSwell()
    {
        Ln(2.4, 19.6, 21.6, 19.6, EdgeDeep, 1.3);

        // The cut, loose and heaped: it gained coming out of the ground.
        AddFace(new[] { new Point(3.2, 19.6), new Point(7, 10.6), new Point(10.8, 19.6) },
                RedFil, Red, 1.2, false);
        P("M7,8.6 v-4.4 M5.2,6 l1.8,-1.8 l1.8,1.8", null, Gold, 1.4);

        // The fill, compacted down: it takes more than it finishes as.
        AddFace(new[]
        {
            new Point(13.4, 19.6), new Point(21, 19.6), new Point(21, 15.2), new Point(13.4, 15.2),
        }, GreenFil, Green, 1.2, false);
        P("M17.2,8.6 v4.4 M15.4,11.2 l1.8,1.8 l1.8,-1.8", null, Gold, 1.4);
    }

    // ================= the dynamic control line =================
    /// <summary>The line's run, as every icon in this set draws it.</summary>
    private static readonly Point[] ControlPath =
    {
        new(3, 16.4), new(9.4, 12.2), new(15, 13.6), new(21, 8.6),
    };

    /// <summary>
    /// The run of the line, in gold, with the ground it influences tapering away either side.
    ///
    /// The band either side is the whole idea of the thing and so it is the whole of the icon:
    /// strong at the line and fading out at the edge, because outside that edge the surface does
    /// not move at all. Drawn as two steps rather than as a gradient so that the edge of the
    /// influence is a line you can see, which is what somebody looks for on a plan.
    /// </summary>
    private void DrawControlLineIcon()
    {
        ControlBand();
        ControlRun();

        foreach (var p in ControlPath) AddDot(p, GoldFil, 2.6);
    }

    private void ControlRun()
    {
        for (int i = 0; i + 1 < ControlPath.Length; i++)
            Ln(ControlPath[i].X, ControlPath[i].Y,
               ControlPath[i + 1].X, ControlPath[i + 1].Y, Gold, 1.9);
    }

    /// <summary>
    /// The ground either side: nearly all of the lift close in, the rest out to the edge, and
    /// nothing past it.
    /// </summary>
    private void ControlBand()
    {
        Offset(5.6, AccentSoft, 0.9, true);
        Offset(2.6, AccentFil, 0, false);
    }

    private void Offset(double by, Brush fill, double th, bool dash)
    {
        var ring = new List<Point>();

        foreach (var p in ControlPath) ring.Add(new Point(p.X, p.Y - by));
        for (int i = ControlPath.Length - 1; i >= 0; i--)
            ring.Add(new Point(ControlPath[i].X, ControlPath[i].Y + by));

        AddFace(ring.ToArray(), fill, th > 0 ? Accent : fill, th > 0 ? th : 0.01, dash);
    }

    /// <summary>The list: three of them, the first one picked out.</summary>
    private void DrawControlLineList()
    {
        Rect(2.6, 3.4, 18.8, 17.2, Glass, EdgeDeep, 1.2);

        for (int i = 0; i < 3; i++)
        {
            double y = 6.8 + i * 4.6;

            AddDot(new Point(5.4, y), i == 0 ? GoldFil : AccentFil, 3.4);
            Ln(8.6, y, i == 0 ? 19 : 16.2, y, i == 0 ? Gold : Dim, 1.4);
        }
    }

    /// <summary>
    /// Editing it: the line with a grip taken hold of, and the figure that follows it.
    ///
    /// The figure is the point of the command. Every other way of revising grading in this program
    /// leaves you to go and ask afterwards what it came to; this one answers while the line is
    /// still in your hand.
    /// </summary>
    private void DrawControlEdit()
    {
        ControlBand();
        ControlRun();

        // The grip in hand, square and hollow the way a grip is drawn.
        Rect(7.6, 10.4, 3.6, 3.6, White, GoldDeep, 1.4);

        // The running total.
        Rect(12.4, 2.6, 8.8, 5.4, PaperFil, EdgeDeep, 1.1);
        Ln(14, 4.5, 19.6, 4.5, Dim, 1.2);
        Ln(14, 6.4, 17.6, 6.4, Dim, 1.2);
    }

    /// <summary>Sliding it: where it was, dashed, where it has gone, and the throw between.</summary>
    private void DrawControlSlide()
    {
        for (int i = 0; i + 1 < ControlPath.Length; i++)
            AddFace(new[]
            {
                new Point(ControlPath[i].X, ControlPath[i].Y + 5.4),
                new Point(ControlPath[i + 1].X, ControlPath[i + 1].Y + 5.4),
            }, null, Dim, 1.3, true);

        ControlRun();

        P("M6.2,20.4 v-5.6 M4.4,17 l1.8,-2.2 l1.8,2.2", null, Gold, 1.4);
    }

    /// <summary>Raising it: the line lifted, with the ground it was sitting on left behind.</summary>
    private void DrawControlRaise()
    {
        Ln(2.4, 19.4, 21.6, 19.4, EdgeDeep, 1.3);

        AddFace(new[]
        {
            new Point(3, 19.4), new Point(21, 19.4),
            new Point(21, 10.4), new Point(15, 15.4), new Point(9.4, 14), new Point(3, 18.2),
        }, AccentFil, Accent, 1.1, false);

        for (int i = 0; i + 1 < ControlPath.Length; i++)
            Ln(ControlPath[i].X, ControlPath[i].Y - 2.6,
               ControlPath[i + 1].X, ControlPath[i + 1].Y - 2.6, Gold, 1.9);

        P("M12,9.4 v-5.6 M10.2,6 l1.8,-2.2 l1.8,2.2", null, Gold, 1.5);
    }

    /// <summary>One vertex: the grip, its elevation flag, and the two runs meeting at it.</summary>
    private void DrawControlVertex()
    {
        Ln(2.6, 17.4, 11.8, 12.6, Dim, 1.6);
        Ln(11.8, 12.6, 21.4, 15.8, Dim, 1.6);

        Rect(9.4, 10.2, 4.8, 4.8, White, GoldDeep, 1.7);
        AddDot(new Point(11.8, 12.6), GoldFil, 2.4);

        Ln(11.8, 10.2, 11.8, 6.6, Gold, 1.3);
        Rect(8.2, 2.4, 11, 4.2, PaperFil, EdgeDeep, 1.1);
        Ln(9.8, 4.5, 17.6, 4.5, Dim, 1.2);
    }

    /// <summary>
    /// The balance: the cut off one side, the fill on the other, and the beam level between.
    ///
    /// Level, because the command is a question rather than a number. The spec allows a target
    /// that is not nought and so does the command, but the thing everybody reaches for it to do is
    /// to make these two the same.
    /// </summary>
    private void DrawControlBalance()
    {
        Ln(3.2, 8.6, 20.8, 8.6, EdgeDeep, 1.6);
        P("M12,8.6 v7.8 M8.4,20 l3.6,-3.6 l3.6,3.6 z", EdgeDeep, EdgeDeep, 1.2);

        // What comes out of the ground, heaped loose on the one side.
        AddFace(new[] { new Point(3.4, 8.6), new Point(10, 8.6), new Point(6.7, 4) },
                RedFil, Red, 1.2, false);

        // And what goes back in, pressed down, on the other.
        AddFace(new[]
        {
            new Point(14, 8.6), new Point(20.6, 8.6), new Point(20.6, 4.4), new Point(14, 4.4),
        }, GreenFil, Green, 1.2, false);
    }

    /// <summary>Keeping it: the line, and the tick that says the surface now has it.</summary>
    private void DrawControlApply()
    {
        ControlBand();
        ControlRun();

        P("M13.6,6.2 l3.2,3.4 l5.2,-6.6", null, Green, 2.4);
    }

    /// <summary>Putting it back: the line, dashed, and the cross that says it never happened.</summary>
    private void DrawControlCancel()
    {
        for (int i = 0; i + 1 < ControlPath.Length; i++)
            AddFace(new[] { ControlPath[i], ControlPath[i + 1] }, null, Dim, 1.7, true);

        P("M14.2,3 l6.6,6.6 M20.8,3 l-6.6,6.6", null, Red, 2.3);
    }

    /// <summary>A takeoff sheet with the cut wedge and the fill wedge on it.</summary>
    private void DrawCutFillReport()
    {
        P("M4,3 h12 l4,4 v14 h-16 z", PaperFil, EdgeDeep, 1.2);
        P("M16,3 v4 h4", null, EdgeDeep, 1.2);

        // Existing ground across the sheet, with what comes off it and what goes on.
        Ln(6, 13.5, 18, 13.5, Dim, 1.2);
        AddFace(new[] { new Point(6, 13.5), new Point(11, 13.5), new Point(8.5, 9.5) }, RedFil, Red, 1.0, false);
        AddFace(new[] { new Point(12, 13.5), new Point(18, 13.5), new Point(15, 17.5) }, GreenFil, Green, 1.0, false);

        // Two ruled figures underneath - the numbers the report prints.
        Ln(6, 19, 12, 19, Dim, 1.1);
        Ln(14, 19, 18, 19, Dim, 1.1);
    }

    /// <summary>A slope running out a stated distance, dimensioned end to end.</summary>
    private void DrawGradeToDistance()
    {
        // The graded edge, then the slope face falling away from it.
        Ln(3.5, 6, 8, 6, Green, 1.8);
        AddFace(new[] { new Point(8, 6), new Point(19, 15), new Point(8, 15) }, AccentFil, Accent, 1.1, false);

        // Dimension line with ticks at both ends - the distance it was told to run.
        Ln(8, 19.5, 19, 19.5, Gold, 1.3);
        Ln(8, 17.5, 8, 21.5, Gold, 1.3);
        Ln(19, 17.5, 19, 21.5, Gold, 1.3);
    }

    /// <summary>A basin section with the water standing at each stage of the table.</summary>
    private void DrawStageStorage()
    {
        // Basin walls, cut from the banks down to the floor.
        P("M3,5 L8.5,18.5 h7 L21,5", null, EdgeDeep, 1.4);

        // Water at three stages, each one wider than the last.
        AddFace(new[] { new Point(9.2, 17), new Point(14.8, 17), new Point(15.5, 18.5), new Point(8.5, 18.5) },
                G("#7FBBFF", "#3D7FE0"), Accent, 0.9, false);
        AddFace(new[] { new Point(6.5, 11), new Point(17.5, 11), new Point(9.2, 17), new Point(14.8, 17) },
                null, AccentSoft, 0.9, false);
        Ln(6.5, 11, 17.5, 11, Accent, 1.2);
        Ln(4.8, 7, 19.2, 7, Accent, 1.2);

        // Staff gauge up the near bank - the elevation each stage is read at.
        Ln(21.5, 5.5, 21.5, 18.5, Gold, 1.2);
        Ln(20.2, 7, 21.5, 7, Gold, 1.1);
        Ln(20.2, 11, 21.5, 11, Gold, 1.1);
        Ln(20.2, 17, 21.5, 17, Gold, 1.1);
    }

    /// <summary>A point marker with the sliders that decide how it comes out.</summary>
    private void DrawPointSettings()
    {
        // The marker: a cross in a circle, the way a set point is drawn.
        Circ(8.5, 9, 5, null, Teal, 1.4);
        Ln(8.5, 3.2, 8.5, 14.8, Teal, 1.2);
        Ln(2.7, 9, 14.3, 9, Teal, 1.2);
        AddDot(new Point(8.5, 9), Teal, 2.4);

        // Two sliders alongside - the settings behind it.
        Ln(13.5, 17.5, 21.5, 17.5, Dim, 1.3);
        AddDot(new Point(16.5, 17.5), Gold, 3.2);
        Ln(13.5, 21, 21.5, 21, Dim, 1.3);
        AddDot(new Point(19.5, 21), Gold, 3.2);
    }

    /// <summary>Stalls with a tally beside them.</summary>
    private void DrawParkingCount()
    {
        // Three stalls, struck as they are painted rather than boxed.
        foreach (double x in new[] { 3.0, 7.0, 11.0 })
        {
            Ln(x, 4, x, 13, Gold, 1.4);
            Ln(x + 4, 4, x + 4, 13, Gold, 1.4);
        }
        Ln(3, 13, 15, 13, Gold, 1.4);

        // The count.
        Ln(4, 17.5, 15, 17.5, Edge, 1.5);
        Ln(4, 21, 12, 21, Dim, 1.3);
        P("M17,17 L19,19.5 L22.5,15", null, Green, 2.0);
    }

    /// <summary>A run of pipe between two structures, with a table beside it.</summary>
    private void DrawNetworkReport()
    {
        // Two structures and the pipe between them.
        Circ(5, 7, 2.4, AccentSoft, Accent, 1.4);
        Circ(5, 18, 2.4, AccentSoft, Accent, 1.4);
        Ln(5, 9.4, 5, 15.6, Accent, 2.0);

        // The table it reads out as.
        Ln(10, 5, 22, 5, Edge, 1.5);
        Ln(10, 9, 22, 9, Dim, 1.2);
        Ln(10, 13, 22, 13, Dim, 1.2);
        Ln(10, 17, 20, 17, Dim, 1.2);
        Ln(10, 21, 18, 21, Dim, 1.2);
    }

    /// <summary>A rectangle placed by its top-left corner.</summary>
    private void Panel(double x, double y, double w, double h, Brush? fill, Brush stroke, double th)
    {
        var r = new Rectangle { Width = w, Height = h, Stroke = stroke, StrokeThickness = th };
        if (fill != null) r.Fill = fill;
        Canvas.SetLeft(r, x);
        Canvas.SetTop(r, y);
        Root.Children.Add(r);
    }

    /// <summary>A viewport frame with a padlock on it.</summary>
    private void DrawViewportLock()
    {
        // The viewport, drawn as a frame with a corner of drawing showing.
        Panel(3, 5, 15, 12, null, Edge, 1.4);
        P("M5,15 L8,11.5 L10.5,13 L14,8.5 L16,10.5", null, Accent, 1.2);

        // The padlock, sitting over its corner.
        P("M15.5,14.5 A 2.6 2.6 0 0 1 20.7,14.5 L20.7,16.5", null, Gold, 1.5);
        Panel(13.8, 16, 8.4, 6, GoldFil, EdgeDeep, 1.1);
        AddDot(new Point(18, 19), EdgeDeep, 1.7);
    }

    /// <summary>Two sheets, one behind the other.</summary>
    private void DrawSheetCopy()
    {
        Panel(3, 3, 13, 16, Glass, Dim, 1.2);
        Panel(8, 6, 13, 16, AccentSoft, Edge, 1.4);

        // A title block strip down the right of the front one, as the sheets have.
        Ln(17.5, 6, 17.5, 22, Edge, 1.1);
        Ln(10, 10, 16, 10, Dim, 1.0);
        Ln(10, 13, 16, 13, Dim, 1.0);
        Ln(10, 16, 14, 16, Dim, 1.0);
    }

    /// <summary>A point with its northing and easting called off it.</summary>
    private void DrawCoordLabel()
    {
        // The point being called out, ticked the way a plat ticks one.
        Ln(4, 17.5, 10, 17.5, Accent, 1.3);
        Ln(7, 14.5, 7, 20.5, Accent, 1.3);
        AddDot(new Point(7, 17.5), GreenFil, 3.4);

        // The leader up to the call-out.
        Ln(8.6, 15.9, 12.5, 11, Dim, 1.1);

        // Two lines of it, standing for N and E.
        Ln(12, 7.5, 22, 7.5, Edge, 1.7);
        Ln(12, 11, 20, 11, Edge, 1.7);
        Ln(12, 4, 18.5, 4, Green, 1.7);
    }

    /// <summary>A run of courses with a curve among them, walked as one figure.</summary>
    private void DrawTraverse()
    {
        P("M3,20 L8,9", null, Green, 2.0);
        P("M8,9 L13,5", null, Green, 2.0);
        P("M13,5 A 6 6 0 0 1 20,10", null, Gold, 2.0);
        P("M20,10 L21.5,18", null, Green, 2.0);

        foreach (var v in new[] { new Point(3, 20), new Point(8, 9), new Point(13, 5),
                                  new Point(20, 10), new Point(21.5, 18) })
            AddDot(v, GreenFil, 2.6);
    }

    /// <summary>A map sheet with a pin dropped on it.</summary>
    private void DrawMapVicinity()
    {
        Panel(3, 4, 18, 16, Glass, Edge, 1.3);
        P("M3,10 L9,8 L15,11 L21,9", null, Dim, 1.1);
        P("M3,16 L8,14.5 L14,17 L21,15", null, Dim, 1.1);
        Ln(11, 4, 11.6, 20, Dim, 1.0);

        Circ(14, 13, 3, GoldFil, EdgeDeep, 1.2);
        Ln(14, 15.5, 14, 19, EdgeDeep, 1.6);
        AddDot(new Point(14, 12.8), EdgeDeep, 1.5);
    }

    /// <summary>A map with a key on it: the service it comes from.</summary>
    private void DrawMapSetup()
    {
        Panel(3, 5, 14, 14, Glass, Dim, 1.2);
        P("M3,11 L8,9.5 L13,12 L17,10.5", null, Dim, 1.1);

        Circ(17.5, 16, 2.6, GoldFil, EdgeDeep, 1.3);
        Ln(19.6, 17.6, 22.5, 20.5, Gold, 1.8);
        Ln(21, 20.5, 22.2, 19.3, Gold, 1.5);
    }

    /// <summary>A shelf of symbols, one being taken off it.</summary>
    private void DrawMapDetails()
    {
        Panel(3, 4, 11, 17, Glass, Dim, 1.2);
        Ln(3, 9.5, 14, 9.5, Dim, 1.0);
        Ln(3, 15, 14, 15, Dim, 1.0);

        AddDot(new Point(6, 7), AccentFil, 2.4);
        Circ(6, 12.3, 1.9, null, Green, 1.3);
        P("M4.4,19 L7.6,19 M6,17.4 L6,20.6", null, Gold, 1.4);

        Circ(19, 15.5, 2.6, GoldFil, EdgeDeep, 1.4);
        Root.Children.Add(new Line
        {
            X1 = 15, Y1 = 12.5, X2 = 17.2, Y2 = 14.2,
            Stroke = Accent, StrokeThickness = 1.3,
            StrokeDashArray = new DoubleCollection { 2, 2 },
        });
    }

    /// <summary>Three shelves of models, one per discipline.</summary>
    private void DrawMapModels()
    {
        Ln(4, 6, 20, 6, Dim, 1.0);
        Circ(7, 4.5, 1.6, null, Accent, 1.3);
        Ln(8.6, 4.5, 18, 4.5, Accent, 1.6);

        Ln(4, 13, 20, 13, Dim, 1.0);
        Ln(6, 10, 18, 10, Edge, 1.6);
        Ln(6, 11.6, 18, 11.6, Dim, 1.0);

        Ln(4, 20, 20, 20, Dim, 1.0);
        Panel(6, 15.5, 12, 3.6, AccentSoft, Edge, 1.2);
    }

    /// <summary>Lines of text with the arrows that shift them.</summary>
    private void DrawMoveAnnotation()
    {
        Ln(7, 8, 18, 8, Edge, 1.7);
        Ln(7, 12, 15, 12, Edge, 1.7);
        Ln(7, 16, 17, 16, Dim, 1.7);

        // The four-way arrow that means "put this somewhere else".
        Ln(12, 19, 12, 23, Accent, 1.5);
        Ln(4, 21, 20, 21, Accent, 1.5);
        P("M4,21 L6.4,19.2 M4,21 L6.4,22.8", null, Accent, 1.4);
        P("M20,21 L17.6,19.2 M20,21 L17.6,22.8", null, Accent, 1.4);
    }

    /// <summary>Lines of text with a pencil over them.</summary>
    private void DrawEditAnnotation()
    {
        Ln(3, 6, 15, 6, Edge, 1.7);
        Ln(3, 10, 12, 10, Edge, 1.7);
        Ln(3, 14, 14, 14, Dim, 1.7);
        Ln(3, 18, 9, 18, Dim, 1.7);

        // The pencil, nib down at the line being changed.
        P("M14.5,19.5 L20.5,13.5 L22.5,15.5 L16.5,21.5 L13.8,22.2 Z", GoldFil, Edge, 1.2);
        Ln(19, 15, 21, 17, Edge, 1.0);
    }

    /// <summary>Returns falling through a sieve, the ground ones coming out below.</summary>
    private void DrawCloudFilter()
    {
        // The mixed scan above.
        int seed = 31;
        for (int i = 0; i < 18; i++)
        {
            seed = (seed * 1103515245 + 12345) & 0x7fffffff;
            double x = 4 + (seed % 1000) / 1000.0 * 16;
            seed = (seed * 1103515245 + 12345) & 0x7fffffff;
            double y = 3 + (seed % 1000) / 1000.0 * 7;
            AddDot(new Point(x, y), (i % 3 == 0) ? GreenFil : Dim, 1.7);
        }

        // The sieve.
        Ln(3, 13, 21, 13, Accent, 1.8);
        foreach (double x in new[] { 6.0, 9.0, 12.0, 15.0, 18.0 })
            Ln(x, 12, x, 14, Accent, 1.1);

        // Only the ground gets through.
        foreach (double x in new[] { 7.0, 11.5, 16.0, 19.0 })
            AddDot(new Point(x, 18.5), GreenFil, 2.1);
        P("M4,21 L9,19.5 L14,20.5 L20,18.8", null, Green, 1.6);
    }

    /// <summary>A scatter of returns in two tones - brown ground, green above - for the ground icons.</summary>
    private void GroundScatter(bool showAbove)
    {
        var brown = F("#B07A45");
        int seed = 19;
        for (int i = 0; i < 26; i++)
        {
            seed = (seed * 1103515245 + 12345) & 0x7fffffff;
            double x = 3 + (seed % 1000) / 1000.0 * 18;
            seed = (seed * 1103515245 + 12345) & 0x7fffffff;
            double y = 3 + (seed % 1000) / 1000.0 * 18;

            // The ground runs as a gentle wave across the lower half.
            double surface = 16 + 1.6 * Math.Sin(x / 3.2);
            bool ground = Math.Abs(y - surface) < 1.8;

            if (ground) AddDot(new Point(x, y), brown, 1.9);
            else if (showAbove && y < surface) AddDot(new Point(x, y), GreenFil, 1.6);
        }
    }

    /// <summary>A pin pushed into the ground of a scan: this point is ground.</summary>
    private void DrawCloudGroundSeed()
    {
        GroundScatter(true);
        P("M2.5,17.5 q4,-2.5 8,-0.5 q4,2 11,-1.5", null, F("#B07A45"), 1.6);
        Ln(12, 16.3, 12, 8.5, Edge, 1.4);
        Circ(12, 6.5, 2.6, GoldFil, GoldDeep, 1.2);
    }

    /// <summary>The scan sorted: ground in brown under the line, everything above in green.</summary>
    private void DrawCloudGround()
    {
        GroundScatter(true);
        P("M2.5,17.5 q4,-2.5 8,-0.5 q4,2 11,-1.5", null, Accent, 1.8);
    }

    /// <summary>Ground returns above, the triangulated surface made from them below.</summary>
    private void DrawCloudGroundSurface()
    {
        var brown = F("#B07A45");
        foreach (var (x, y) in new[] { (4.0, 4.5), (8.5, 3.5), (13.0, 5.0), (17.5, 3.8), (20.5, 5.2), (6.5, 7.0), (15.5, 7.2) })
            AddDot(new Point(x, y), brown, 1.7);

        Ln(12, 8.5, 12, 11, Accent, 1.4);
        P("M10.2,9.6 L12,11.6 L13.8,9.6", null, Accent, 1.4);

        // A strip of triangles, shaded like ground.
        var mesh = G("#66C8A06A", "#338C5C2B");
        AddFace(new[] { new Point(3, 20), new Point(8, 14), new Point(12, 20.5) }, mesh, brown, 1.1, false);
        AddFace(new[] { new Point(8, 14), new Point(14, 13.5), new Point(12, 20.5) }, mesh, brown, 1.1, false);
        AddFace(new[] { new Point(14, 13.5), new Point(21, 15), new Point(12, 20.5) }, mesh, brown, 1.1, false);
        AddFace(new[] { new Point(21, 15), new Point(21.5, 21), new Point(12, 20.5) }, mesh, brown, 1.1, false);
    }

    /// <summary>Nested contour loops round a rise, the index one heavier.</summary>
    private void DrawCloudContours()
    {
        var brown = F("#B07A45");
        P("M3,20 C6,13 18,12 21,19", null, F("#7FD4D4"), 1.3);
        P("M5.5,19.5 C8,9 16,8.5 19,18.5", null, brown, 2.1);
        P("M8.5,18.5 C10,11.5 14.5,11.5 16,18", null, F("#7FD4D4"), 1.3);
        Ln(2.5, 21.5, 21.5, 21.5, Dim, 1.0);
        Circ(12.2, 14.8, 1.3, GoldFil, null, 0);
    }

    // ---- the point cloud selection toolbar ----

    private static readonly Brush PickPink = F("#FF2DAA");

    /// <summary>A scatter of scan returns: those <paramref name="picked"/> says are taken, in pink.</summary>
    private void SelScatter(Func<double, double, bool> picked, double dim = 1.3)
    {
        int seed = 11;
        for (int i = 0; i < 30; i++)
        {
            seed = (seed * 1103515245 + 12345) & 0x7fffffff;
            double x = 3 + (seed % 1000) / 1000.0 * 18;
            seed = (seed * 1103515245 + 12345) & 0x7fffffff;
            double y = 3 + (seed % 1000) / 1000.0 * 18;

            bool on = picked(x, y);
            AddDot(new Point(x, y), on ? PickPink : Violet, on ? 1.8 : dim);
        }
    }

    private static bool InTriangle(double x, double y)
    {
        // Inside the polygon drawn in the polygon icon: (5,17) (12,5) (19,16).
        static double Side(double ax, double ay, double bx, double by, double x, double y) => (bx - ax) * (y - ay) - (by - ay) * (x - ax);
        double a = Side(5, 17, 12, 5, x, y), b = Side(12, 5, 19, 16, x, y), c = Side(19, 16, 5, 17, x, y);
        return (a >= 0 && b >= 0 && c >= 0) || (a <= 0 && b <= 0 && c <= 0);
    }

    /// <summary>Points taken by a polygon clicked round them, its corners marked.</summary>
    private void DrawCloudSelPolygon()
    {
        SelScatter(InTriangle);
        P("M5,17 L12,5 L19,16 Z", null, Edge, 1.2);
        foreach (var (x, y) in new[] { (5.0, 17.0), (12.0, 5.0), (19.0, 16.0) })
            Rect(x - 1.4, y - 1.4, 2.8, 2.8, Edge, Edge, 0.6);
    }

    /// <summary>Points taken by a freehand loop, with the lasso's tail.</summary>
    private void DrawCloudSelLasso()
    {
        SelScatter((x, y) => Math.Pow((x - 12) / 7.5, 2) + Math.Pow((y - 10.5) / 5.5, 2) < 1);
        P("M12,5 C18,4.5 20.5,8.5 19.3,12 C18,15.6 13,16.5 9,15.6 C5,14.6 3.6,11 4.6,8.3 C5.8,5.6 8.5,5.1 12,5 Z", null, Edge, 1.2);
        P("M9,15.6 C8,18 9.5,19.5 8,21.5", null, Edge, 1.2);
    }

    /// <summary>A brush laying a pink stroke over the returns.</summary>
    private void DrawCloudSelBrush()
    {
        SelScatter((x, y) => Math.Abs(y - (17 - 0.55 * x)) < 2.6 && x < 15);
        P("M3.5,16 C6,13 9,12 12.5,9.5", null, F("#88FF2DAA"), 4.5);
        P("M14.5,9.5 L19.5,4.5 L21,6 L16,11 Z", GoldFil, GoldDeep, 1.0);
        P("M14.5,9.5 C13,9.2 12,10.5 12,12 C13.6,12 14.9,11 16,11 Z", F("#B07A45"), null, 0);
    }

    /// <summary>The picked half and the rest swapping over.</summary>
    private void DrawCloudSelInvert()
    {
        SelScatter((x, y) => x < 12);
        Ln(12, 3, 12, 21, Dim, 1.0);
        P("M7,4.2 C9.5,2.2 14.5,2.2 17,4.2", null, Edge, 1.2);
        P("M15.2,2.6 L17.2,4.3 L15,5.4", null, Edge, 1.2);
    }

    /// <summary>The returns with nothing picked.</summary>
    private void DrawCloudSelClear()
    {
        SelScatter((_, _) => false, 1.6);
        Rect(5, 5, 14, 14, null, Dim, 1.1);
        Ln(4, 20, 20, 4, Red, 1.4);
    }

    /// <summary>A patch of picked returns going in the bin.</summary>
    private void DrawCloudSelDelete()
    {
        foreach (var (x, y) in new[] { (5.0, 4.0), (8.0, 6.0), (6.0, 8.5), (10.0, 3.5), (9.5, 8.0) })
            AddDot(new Point(x, y), PickPink, 1.8);
        P("M10.5,11 L20,11 L18.7,21 L11.8,21 Z", RedFil, Red, 1.0);
        Ln(9.5, 11, 21, 11, Red, 1.4);
        Ln(13.6, 13.5, 13.9, 19, F("#88FFFFFF"), 0.9);
        Ln(16.9, 13.5, 16.6, 19, F("#88FFFFFF"), 0.9);
    }

    /// <summary>Only the returns inside the frame left; the rest faded out.</summary>
    private void DrawCloudIsolate()
    {
        SelScatter((x, y) => x > 7.5 && x < 16.5 && y > 7.5 && y < 16.5, 0.9);
        Rect(7, 7, 10, 10, null, Accent, 1.4);
    }

    /// <summary>The whole scan back, and the step-back arrow.</summary>
    private void DrawCloudUnisolate()
    {
        SelScatter((_, _) => false);
        Rect(7, 7, 10, 10, null, Dim, 1.0);
        P("M14.2,17.9 a3.2,3.2 0 1 1 1,2.4", null, Green, 1.5);
        P("M13.4,15.4 l0.8,2.4 l2.3,-0.8", null, Green, 1.4);
    }

    /// <summary>Only the ground left, the returns above it struck out.</summary>
    private void DrawCloudHideAbove()
    {
        GroundScatter(false);
        P("M2.5,17.5 q4,-2.5 8,-0.5 q4,2 11,-1.5", null, F("#B07A45"), 1.6);
        Circ(12, 7.5, 4.2, null, Dim, 1.3);
        Ln(9.2, 4.8, 14.8, 10.2, Red, 1.6);
    }

    /// <summary>A scatter of returns with a window taking a bite out of it.</summary>
    private void DrawCloudCrop()
    {
        // The scan, thinning outside the window.
        int seed = 7;
        for (int i = 0; i < 34; i++)
        {
            seed = (seed * 1103515245 + 12345) & 0x7fffffff;
            double x = 3 + (seed % 1000) / 1000.0 * 18;
            seed = (seed * 1103515245 + 12345) & 0x7fffffff;
            double y = 3 + (seed % 1000) / 1000.0 * 18;

            bool keep = x > 7 && x < 18 && y > 6 && y < 17;
            AddDot(new Point(x, y), keep ? GreenFil : Dim, keep ? 2.0 : 1.4);
        }

        // The window itself, drawn as a crop frame rather than a closed box.
        foreach (var (a, b) in new[]
        {
            ((7.0, 4.5), (7.0, 18.5)), ((18.0, 4.5), (18.0, 18.5)),
            ((5.5, 6.0), (19.5, 6.0)), ((5.5, 17.0), (19.5, 17.0)),
        })
            Ln(a.Item1, a.Item2, b.Item1, b.Item2, Accent, 1.3);
    }

    /// <summary>Two scans, with a tick against the one being worked on.</summary>
    private void DrawCloudCurrent()
    {
        // The one not current, behind and dimmed.
        P("M3.5,8 C3.5,5.5 6,4 8,4.8 C9,3 12,3 12.8,5 C14.5,4.6 16,6 15.6,8 Z", null, Dim, 1.2);

        // The current one, in front.
        P("M7,17 C7,14 9.5,12.3 11.8,13.2 C13,11 16.5,11 17.4,13.4 C19.6,13 21.3,14.8 20.8,17 Z",
          AccentSoft, Accent, 1.4);

        // The tick that says which.
        P("M14,20.5 L16.2,22.6 L20.5,18.2", null, Green, 2.0);
    }

    /// <summary>Points lifted from one datum to another.</summary>
    /// <summary>A typical section: crown, curb and walk, the way one is drawn on a detail.</summary>
    private void DrawAssembly()
    {
        // The baseline everything is measured from.
        Ln(12, 3.5, 12, 21, Dim, 1.0);

        // Half a section each side: lane falling away, up the curb, out along the walk.
        P("M12,10 L5.6,11.6 L5.6,9.2 L3.4,9.6 L1.6,9.6", null, Accent, 1.8);
        P("M12,10 L18.4,11.6 L18.4,9.2 L20.6,9.6 L22.4,9.6", null, Accent, 1.8);

        // The breaks, which is what a section is actually a list of.
        foreach (var (x, y) in new[] { (12.0, 10.0), (5.6, 11.6), (5.6, 9.2),
                                       (18.4, 11.6), (18.4, 9.2) })
            AddDot(new Point(x, y), GoldFil, 2.0);

        // Dimension line under it, because a section is nothing without its widths.
        Ln(2.4, 17.4, 21.6, 17.4, EdgeDeep, 1.1);
        P("M2.4,17.4 L4.2,16.4 M2.4,17.4 L4.2,18.4", null, EdgeDeep, 1.0);
        P("M21.6,17.4 L19.8,16.4 M21.6,17.4 L19.8,18.4", null, EdgeDeep, 1.0);
    }

    /// <summary>A triangulated surface with its figures listed beside it.</summary>
    private void DrawSurfaceReport()
    {
        // The TIN, seen in plan.
        P("M2.5,17.5 L7.5,9.5 L12.5,15.5 L2.5,17.5 Z", AccentSoft, Accent, 1.3);
        P("M7.5,9.5 L12.5,15.5 L14,8.5 Z", Glass, Accent, 1.3);
        foreach (var (x, y) in new[] { (2.5, 17.5), (7.5, 9.5), (12.5, 15.5), (14.0, 8.5) })
            AddDot(new Point(x, y), AccentFil, 2.0);

        // The numbers off it.
        foreach (double y in new[] { 6.5, 9.5, 12.5 })
            Ln(16.5, y, 21.5, y, Edge, 1.3);
    }

    /// <summary>A section, and the line it is pinned to running through it.</summary>
    private void DrawAttachProfile()
    {
        // The section, cut short either side so the line reads as the thing through it.
        P("M3,15 L8,15 L10,11.5 L14,11.5 L16,15 L21,15", null, EdgeDeep, 1.6);

        // The corridor line it hangs off, and the knot where it is held.
        Ln(12, 3, 12, 21, GreenFil, 1.6);
        Ln(9.4, 11.5, 14.6, 11.5, GreenFil, 1.6);
        AddDot(new Point(12, 11.5), GreenFil, 2.6);
    }

    /// <summary>Ground and a proposed grade crossing: cut on one side, fill on the other.</summary>
    private void DrawEarthwork()
    {
        // The ground as surveyed.
        P("M2.5,9 C7,7.5 10,14.5 14,15.5 C17.5,16.4 20,14 21.5,12.5", null, EdgeDeep, 1.6);

        // The grade being built to, crossing it.
        P("M2.5,15 L21.5,9.5", null, Accent, 1.9);

        // Cut where the ground is above the grade, hatched down to it.
        foreach (double x in new[] { 5.0, 6.6, 8.2 })
            Ln(x, 12.6 - (x - 5) * 0.36, x, 14.3 - (x - 5) * 0.29, RedFil, 1.1);

        // Fill where it is below.
        foreach (double x in new[] { 15.4, 17.0, 18.6 })
            Ln(x, 11.4 - (x - 15.4) * 0.29, x, 15.2 - (x - 15.4) * 0.62, GreenFil, 1.1);

        AddDot(new Point(11.6, 13.1), GoldFil, 2.2);
    }

    /// <summary>A section with its materials counted off it.</summary>
    private void DrawQuantities()
    {
        // The section, in layers, because that is what is being counted.
        Rect(3, 8.5, 12, 2.2, AccentSoft, Accent, 1.3);
        Rect(3, 10.7, 12, 3.0, Glass, EdgeDeep, 1.2);
        Ln(3, 13.7, 15, 13.7, Dim, 1.2);

        // The tally beside it.
        foreach (double y in new[] { 8.6, 11.4, 14.2, 17.0 })
        {
            Ln(17, y, 21.5, y, Edge, 1.3);
            AddDot(new Point(15.6, y), GoldFil, 1.7);
        }
    }

    /// <summary>A shape up in the air and its shadow on the ground under it.</summary>
    private void DrawProject2D()
    {
        // The design, up where it was built.
        P("M3.5,9.5 L9,6 L15,8.5 L20.5,5", null, Accent, 1.9);
        foreach (var (x, y) in new[] { (3.5, 9.5), (9.0, 6.0), (15.0, 8.5), (20.5, 5.0) })
            AddDot(new Point(x, y), AccentFil, 2.0);

        // Dropping to the ground.
        foreach (var x in new[] { 3.5, 9.0, 15.0, 20.5 })
            Root.Children.Add(new Line
            {
                X1 = x, Y1 = x == 3.5 ? 9.5 : x == 9.0 ? 6.0 : x == 15.0 ? 8.5 : 5.0,
                X2 = x, Y2 = 18.5,
                Stroke = Dim, StrokeThickness = 1.0,
                StrokeDashArray = new DoubleCollection { 2, 2 },
            });

        // The flat copy, all at the one level.
        Ln(2.5, 18.5, 21.5, 18.5, EdgeDeep, 1.2);
        P("M3.5,18.5 L20.5,18.5", null, Teal, 2.2);
        foreach (var x in new[] { 3.5, 9.0, 15.0, 20.5 })
            AddDot(new Point(x, 18.5), TealFil, 2.0);
    }

    /// <summary>A street section between its right of way lines: the standard drawing.</summary>
    private void DrawStreetSection()
    {
        // Right of way each side.
        foreach (double x in new[] { 2.2, 21.8 })
            Root.Children.Add(new Line
            {
                X1 = x, Y1 = 4, X2 = x, Y2 = 21,
                Stroke = Dim, StrokeThickness = 1.0,
                StrokeDashArray = new DoubleCollection { 3, 2 },
            });

        // Walk, curb, crowned roadway, curb, walk.
        P("M2.8,13.2 L6.2,13.6 L6.2,15.4 L7.4,15.8 L12,14.4 L16.6,15.8 L17.8,15.4 L17.8,13.6 L21.2,13.2",
          null, Accent, 1.9);

        // The crown, called out as it is on the plan.
        Ln(12, 14.4, 12, 10.4, GoldDeep, 1.0);
        P("M12,10.4 L10.9,11.8 M12,10.4 L13.1,11.8", null, GoldDeep, 1.0);

        // Subgrade under it all.
        P("M6.2,17.4 L12,16.2 L17.8,17.4", null, EdgeDeep, 1.2);
    }

    // ================= the profile builder's palette =================
    //
    // Six tabs, and every one of them is a piece of a road seen end on — which is what
    // the tab is for. They are drawn to the same idea as one another: the thing itself in
    // blue, the ground it sits on in grey, and whatever makes it that piece rather than
    // its neighbour called out in amber.

    /// <summary>A whole street: crown, curbs, walks. The tab of finished sections.</summary>
    private void DrawPaletteProfiles()
    {
        // Curb, crowned roadway, curb — the shape of an ordinary street end on.
        P("M3,15.4 L6.4,15.4 L6.4,13.4 L7.6,13 L12,11.6 L16.4,13 L17.6,13.4 L17.6,15.4 L21,15.4",
          null, Accent, 1.9);

        // The crown, which is what makes it a street rather than a slab.
        Ln(12, 11.6, 12, 7.6, GoldDeep, 1.0);
        P("M12,7.6 L10.9,9 M12,7.6 L13.1,9", null, GoldDeep, 1.0);

        // Ground under it.
        P("M2.6,18.4 L21.4,18.4", null, Dim, 1.2);
    }

    /// <summary>Pavement falling away at a cross slope, with a lane line on it.</summary>
    private void DrawPaletteLanes()
    {
        // The running surface, falling both ways from the crown.
        P("M3,10.4 L12,8.8 L21,10.4", null, Accent, 2.0);

        // What it is made of: surface course over base.
        P("M3,10.4 L12,8.8 L21,10.4 L21,13 L12,11.4 L3,13 Z", AccentSoft, AccentDeep, 0.9);
        P("M3,13 L12,11.4 L21,13 L21,16 L12,14.4 L3,16 Z", null, EdgeDeep, 0.9);

        // The stripe down the middle, which is what says lane.
        Ln(12, 8.8, 12, 6, Gold, 1.4);
    }

    /// <summary>Pavement, then a steeper unpaved edge falling off it.</summary>
    private void DrawPaletteShoulders()
    {
        // Half a roadway, then the shoulder breaking away at a steeper fall.
        P("M3,10 L12,11.2", null, Accent, 2.0);
        P("M12,11.2 L17,13.6", null, Gold, 2.0);

        // And the ground carrying on down from the end of it.
        P("M17,13.6 L21,17.4", null, Dim, 1.4);

        // The break itself, which is the whole point of the piece.
        Root.Children.Add(new Ellipse
        {
            Width = 3.4, Height = 3.4, Fill = GoldFil,
            Margin = new Thickness(10.3, 9.5, 0, 0),
        });
    }

    /// <summary>Gutter pan, curb face, back of curb — the L that edges a road.</summary>
    private void DrawPaletteCurbs()
    {
        // Road in from the left, down the pan to the flowline, up the face, along the back.
        P("M2.6,12.6 L8.4,13.4 L11.4,14.6 L11.4,9.2 L15.4,9.2", null, Accent, 2.1);

        // The concrete it is made of, which is what a curb mostly is.
        P("M11.4,14.6 L11.4,9.2 L15.4,9.2 L15.4,17.4 L11.4,17.4 L8.4,16.2 L8.4,13.4 Z",
          AccentSoft, AccentDeep, 0.9);

        // The face, called out: it is the dimension anybody asks about first.
        Ln(10.1, 9.2, 10.1, 14.6, GoldDeep, 1.0);
        P("M10.1,9.2 L9.2,10.3 M10.1,14.6 L9.2,13.5", null, GoldDeep, 1.0);
    }

    /// <summary>Parkway and a walk, up behind the back of the curb.</summary>
    private void DrawPaletteBehind()
    {
        // The back of the curb on the left, to say where this sits.
        P("M3.4,8.6 L3.4,15.4", null, Dim, 1.6);

        // Parkway falling to the road, then the walk itself.
        P("M3.4,10.4 L9.6,11.6", null, Dim, 1.6);
        P("M9.6,11.6 L18.4,12.6", null, Accent, 2.1);

        // The walk as a slab, because it is poured and not graded.
        P("M9.6,11.6 L18.4,12.6 L18.4,14.6 L9.6,13.6 Z", AccentSoft, AccentDeep, 0.9);

        // Which stretch is the walk.
        Ln(9.6, 16.6, 18.4, 16.6, GoldDeep, 1.0);
        P("M9.6,16.6 L10.7,15.7 M18.4,16.6 L17.3,15.7", null, GoldDeep, 1.0);
    }

    /// <summary>A dropped curb with a ramp climbing off it: what a curb ramp is.</summary>
    private void DrawPaletteRamps()
    {
        P("M2.6,14.6 L8,15.4 L10.2,16.2 L10.2,15 L18.4,9.4", null, Accent, 2.1);

        P("M10.2,15 L18.4,9.4 L18.4,11.6 L10.2,17 L10.2,16.2 L8,15.4 L8,17 Z",
          AccentSoft, AccentDeep, 0.9);

        // The running slope, which is the number the whole thing is judged on.
        P("M12.4,17.8 L18.8,13.4", null, GoldDeep, 1.0);
        P("M18.8,13.4 L17.2,13.6 M18.8,13.4 L18.5,15", null, GoldDeep, 1.0);
    }

    /// <summary>
    /// A section with a dimension under it: what a detail is, as against a section.
    ///
    /// The shape alone is a section. What makes it a detail is that it is dimensioned and
    /// lettered, so the dimension line is the subject of the icon and the section is what
    /// it is measuring.
    /// </summary>
    private void DrawSectionDetail()
    {
        // The section: a crown falling to a curb, and a walk behind it.
        P("M2.6,10.2 L9.6,11.6 L9.6,8.6 L12,8.4 L18.6,7.6", null, Accent, 2.1);

        // The dimension under it, with a head at each end — the thing that is being drawn.
        P("M3.4,16.4 L18.2,16.4", null, EdgeDeep, 1.1);
        P("M3.4,16.4 L5.6,15.4 L5.6,17.4 Z", EdgeDeep, EdgeDeep, 0.6);
        P("M18.2,16.4 L16,15.4 L16,17.4 Z", EdgeDeep, EdgeDeep, 0.6);

        // Extension lines, which are what tie the dimension to the section.
        P("M3.4,12.4 L3.4,17.4 M18.2,9.2 L18.2,17.4", null, Dim, 0.9);

        // A figure over the line, lettered rather than written: at this size a number is
        // a smudge, and what has to read is that there is one.
        P("M9,13.6 L13,13.6", null, Gold, 1.6);

        // The slope, which is the other half of what a detail says.
        P("M12.6,20.4 L19.6,20.4 M17.6,19.2 L19.6,20.4 L17.6,21.6", null, GoldDeep, 1.0);
    }

    /// <summary>The detail leaving: dimensioned linework going out to a file.</summary>
    private void DrawDetailExport()
    {
        // The sheet it becomes.
        Rect(3.2, 3.6, 11.6, 15.2, PaperFil, EdgeDeep, 1.1);

        // The detail on it — the section, its dimension, and a line of lettering.
        P("M5.4,9.4 L9.2,10.2 L9.2,8.4 L10.4,8.3 L12.8,7.8", null, AccentDeep, 1.4);
        P("M5.4,12.6 L12.8,12.6", null, Dim, 0.8);
        P("M5.4,14.6 L11.4,14.6 M5.4,16.4 L9.8,16.4", null, Dim, 1.0);

        // And out. The arrow is what separates this from drawing one.
        P("M14.4,19.4 L21,19.4", null, Green, 1.8);
        P("M21.6,19.4 L18.4,17.6 L18.4,21.2 Z", GreenFil, Green, 1.0);
    }

    /// <summary>A slope run out from the edge until it meets the ground.</summary>
    private void DrawPaletteDaylight()
    {
        // The edge of what is built, and the slope leaving it.
        P("M3,9.4 L8.2,9.4", null, Accent, 2.1);
        P("M8.2,9.4 L15.6,16.2", null, Gold, 2.1);

        // Existing ground, which is what it is chasing.
        P("M3.2,18.2 L9,17.4 L14.4,16.6 L21,14.4", null, Dim, 1.5);

        // The catch: where the two meet, which is the only point that matters.
        Root.Children.Add(new Ellipse
        {
            Width = 4.2, Height = 4.2, Fill = GreenFil,
            Margin = new Thickness(13.5, 14.1, 0, 0),
        });
    }

    /// <summary>A section repeated down a baseline: what a corridor is.</summary>
    private void DrawCorridor()
    {
        // The baseline running away up the sheet.
        P("M4,21.5 C9,17 13,12 20,4.5", null, Gold, 1.6);

        // Sections struck across it at stations, shorter as they go away.
        P("M2.2,19.6 L8.6,17.2", null, Accent, 1.6);
        P("M5.4,15.4 L11.4,13.2", null, Accent, 1.5);
        P("M9.2,11.4 L14.6,9.4", null, Accent, 1.4);
        P("M13.6,7.4 L18.2,5.6", null, Accent, 1.3);

        // The strings that join them, which is what comes out of the build.
        P("M2.2,19.6 C5.4,17.4 9.6,13.4 13.6,7.4", null, Teal, 1.4);
        P("M8.6,17.2 C11.4,15.2 14.8,11.4 18.2,5.6", null, Teal, 1.4);
    }

    /// <summary>A design line with a bulb over it: this discipline, shown or hidden.</summary>
    /// <summary>
    /// A design line read as 3D geometry: the same line twice, once lying flat on the ground
    /// plane and once lifted to the elevations it carries, with the risers between them. Which
    /// is what the command says - the plan length against the slope length.
    /// </summary>
    private void DrawGeometry3D()
    {
        // The ground plane it is measured over, drawn in isometric so the lift reads as height.
        P("M2,16.5 L9,20.5 L22,14 L15,10 Z", null, F("#44C9CFD6"), 1.1);

        // The line as the paper has it, flat on that plane.
        var flat = new[] { (4.6, 15.6), (9.4, 18.3), (14.4, 15.8), (19.8, 13.1) };
        var dash = new Path
        {
            Data = Geometry.Parse("M4.6,15.6 L9.4,18.3 L14.4,15.8 L19.8,13.1"),
            Stroke = EdgeDeep, StrokeThickness = 1.2,
            StrokeDashArray = new DoubleCollection { 2, 1.5 },
        };
        Root.Children.Add(dash);

        // And the same line at the elevations it carries, which is the one that gets built.
        var up = new[] { (4.6, 11.2), (9.4, 12.1), (14.4, 7.6), (19.8, 5.4) };
        P("M4.6,11.2 L9.4,12.1 L14.4,7.6 L19.8,5.4", null, Accent, 1.9);

        // The rise at each vertex, which is the whole of the difference between the two.
        for (int i = 0; i < flat.Length; i++)
            Ln(flat[i].Item1, flat[i].Item2, up[i].Item1, up[i].Item2, Ice, 1.0);

        foreach (var (x, y) in up) AddDot(new Point(x, y), AccentFil, 2.2);
    }

    private void DrawDesignLineShow()
    {
        // The design line, with its vertices, running along the bottom.
        P("M2.5,19.5 L8,15.5 L14,18 L21.5,12.5", null, Accent, 1.8);
        foreach (var (x, y) in new[] { (2.5, 19.5), (8.0, 15.5), (14.0, 18.0), (21.5, 12.5) })
            AddDot(new Point(x, y), AccentFil, 2.2);

        // The bulb that says whether you are looking at them.
        P("M12,2.4 A4.2,4.2 0 0,1 14.6,9.9 L14.6,11.2 L9.4,11.2 L9.4,9.9 A4.2,4.2 0 0,1 12,2.4 Z",
          GoldFil, GoldDeep, 1.2);
        Ln(9.8, 12.4, 14.2, 12.4, GoldDeep, 1.3);

        // Light coming off it, so it reads as lit rather than as a jar.
        Ln(5.6, 6.4, 7.2, 6.4, Gold, 1.2);
        Ln(16.8, 6.4, 18.4, 6.4, Gold, 1.2);
        Ln(6.9, 2.6, 8.1, 3.6, Gold, 1.2);
        Ln(17.1, 2.6, 15.9, 3.6, Gold, 1.2);
    }

    /// <summary>A wet well with a pump in it and the discharge climbing away.</summary>
    private void DrawSumpPump()
    {
        // The basin, cut open, with what is standing in it.
        P("M4,9 L4,21 A2,2 0 0,0 6,23 L14,23 A2,2 0 0,0 16,21 L16,9",
          Glass, Edge, 1.5);
        P("M3.4,14.6 L16.6,14.6 L16.6,22.2 A1.4,1.4 0 0,1 15.2,23.4 L4.8,23.4 A1.4,1.4 0 0,1 3.4,22.2 Z",
          AccentSoft, null, 0);
        Ln(3.4, 14.6, 16.6, 14.6, Ice, 1.2);

        // The pump on the floor of it.
        Rect(7.2, 17.6, 5.6, 4.4, AccentFil, AccentDeep, 1.2);

        // The discharge: up out of the well, through an elbow, and away.
        P("M10,17.6 L10,7.6 A3,3 0 0,1 13,4.6 L21.5,4.6", null, Teal, 2.0);

        // The float that starts it.
        Circ(14.2, 12.4, 1.5, GoldFil, GoldDeep, 1.1);
        Ln(14.2, 10.9, 14.2, 8.2, GoldDeep, 1.0);
    }

    /// <summary>Three leaders swung onto one direction, against the line they were taken from.</summary>
    private void DrawLabelAlign()
    {
        // The line the labels are being squared to.
        Ln(2.5, 19.5, 21.5, 15.5, Dim, 1.5);

        // Three points on it, each with a leader running off at the same angle, and a
        // bar for the label at the end of each.
        var feet = new[] { (5.0, 18.7), (11.0, 17.4), (17.0, 16.2) };
        foreach (var (x, y) in feet)
        {
            AddDot(new Point(x, y), AccentFil, 2.6);
            Ln(x, y, x + 1.9, y - 8.2, Accent, 1.4);
            Ln(x + 1.9, y - 8.2, x + 6.4, y - 8.2, Edge, 1.6);
        }

        // The one that was out of line, shown swinging onto it.
        P("M18.6,4.6 A7.4,7.4 0 0,0 13.1,2.4", null, GoldDeep, 1.2);
        P("M13.1,2.4 L15.0,1.4 M13.1,2.4 L14.4,4.1", null, GoldDeep, 1.2);
    }

    /// <summary>A field of points with a glass over some of them: searching picks a few out.</summary>
    private void DrawPointSearch()
    {
        foreach (var (x, y) in new[] { (4.0, 5.0), (11.0, 4.0), (18.5, 6.5),
                                       (4.5, 12.0), (5.0, 19.0), (12.0, 20.0) })
            AddDot(new Point(x, y), Dim, 2.6);

        // The two the glass has found, picked out in the accent colour.
        AddDot(new Point(12.5, 12.0), AccentFil, 3.2);
        AddDot(new Point(17.0, 15.0), AccentFil, 3.2);

        Circ(14.5, 13.0, 6.2, Glass, Accent, 1.7);
        Ln(18.9, 17.4, 21.6, 20.1, AccentDeep, 2.4);
    }

    private void DrawDatum()
    {
        // The datum they came off, and the one they are going to.
        Ln(3, 17, 21, 17, Dim, 1.3);
        Ln(3, 9, 21, 9, Edge, 1.6);

        // Three points, and the lift.
        foreach (double x in new[] { 6.5, 12.0, 17.5 })
        {
            AddDot(new Point(x, 17), Dim, 2.0);
            AddDot(new Point(x, 9), GreenFil, 2.8);
            Root.Children.Add(new Line
            {
                X1 = x, Y1 = 15.6, X2 = x, Y2 = 10.6,
                Stroke = Green, StrokeThickness = 1.2,
                StrokeDashArray = new DoubleCollection { 2, 1.6 },
            });
        }

        P("M12,10.6 L10.4,12.6 M12,10.6 L13.6,12.6", null, Green, 1.5);
    }

    /// <summary>A point standing at elevation over the ground plane it drops to.</summary>
    private void DrawPoint3D()
    {
        // The plane the drawing flattens onto.
        AddFace(new[] { new Point(3, 17), new Point(12, 13), new Point(21, 17), new Point(12, 21) },
                AccentSoft, Edge, 1.1, false);

        // The drop from the shot to where it would land flat.
        Root.Children.Add(new Line
        {
            X1 = 12, Y1 = 6.5, X2 = 12, Y2 = 17,
            Stroke = Dim, StrokeThickness = 1.1,
            StrokeDashArray = new DoubleCollection { 2, 2 },
        });

        // The point itself, up at its elevation.
        AddDot(new Point(12, 17), Dim, 3.0);
        AddDot(new Point(12, 6.5), GreenFil, 5.4);
        Ln(8.5, 6.5, 15.5, 6.5, Green, 1.3);
        Ln(12, 3, 12, 10, Green, 1.3);
    }

    /// <summary>A break line running over ground that is pulled up to meet it.</summary>
    private void DrawSurfaceLine()
    {
        // The ground either side, dropping away from the line.
        P("M2,19 L7.5,14 L12,16 L16.5,11 L22,13", null, EdgeDeep, 1.2);
        P("M2,22 L7.5,17.5 L12,19.5 L16.5,15 L22,16.8", null, Dim, 1.0);

        // The line itself, sitting above and holding them.
        P("M3,13 L8.5,7.5 L13.5,9.5 L21,3.5", null, Green, 2.1);
        foreach (var v in new[] { new Point(3, 13), new Point(8.5, 7.5),
                                  new Point(13.5, 9.5), new Point(21, 3.5) })
            AddDot(v, GreenFil, 3.2);

        // Ties down to the surface, which is what a break line does.
        Ln(8.5, 8.6, 7.5, 13.4, Green, 0.9);
        Ln(13.5, 10.6, 12, 15.4, Green, 0.9);
    }

    /// <summary>An arc held by its radial rather than by a tangent.</summary>
    private void DrawNonTangentCurve()
    {
        // The radius point, and the radial out to where the curve starts.
        AddDot(new Point(5, 19), GreenFil, 3.4);
        Root.Children.Add(new Line
        {
            X1 = 5, Y1 = 19, X2 = 17.5, Y2 = 7.5,
            Stroke = Dim, StrokeThickness = 1.1,
            StrokeDashArray = new DoubleCollection { 2.2, 2.2 },
        });

        // The arc, swung about that point.
        P("M17.5,7.5 A 17 17 0 0 1 21.5,17.5", null, Green, 2.1);

        // The right angle at the start, which is what the radial fixes.
        P("M15.6,5.8 L14,7.7 L15.9,9.3", null, Accent, 1.2);
        AddDot(new Point(17.5, 7.5), GreenFil, 3.2);
        AddDot(new Point(21.5, 17.5), GreenFil, 3.2);
    }

    // ===================== civil design: street =====================
    private void DrawCenterline()
    {
        // road band
        P("M2.5,8 h19 v8 h-19 z", AsphaltFil, EdgeDeep, 1.2);
        // dash-dot centerline
        Ln(3.5, 12, 8, 12, Gold, 1.6);
        AddDot(new Point(10, 12), Gold, 2);
        Ln(12, 12, 16.5, 12, Gold, 1.6);
        AddDot(new Point(18.5, 12), Gold, 2);
    }

    private void DrawProfile()
    {
        Ln(3, 4, 3, 20, EdgeDeep, 1.3);
        Ln(3, 20, 21.5, 20, EdgeDeep, 1.3);
        P("M3.5,16 L8,9.5 L13,13 L17.5,7 L21,10", null, Accent, 2.1);
        P("M3.5,18.5 q5,-2 9,-0.5 q5,1.5 8.5,-2", null, F("#C79A5E"), 1.5);
    }

    private void DrawCrossSection()
    {
        Ln(2.5, 19, 21.5, 19, EdgeDeep, 1.2);
        P("M3,15 L7.5,11.5 L16.5,11.5 L21,15", AsphaltFil, EdgeDeep, 1.4);
        Ln(12, 11.5, 12, 8, Gold, 1.4);          // crown
        AddDot(new Point(12, 7.2), Gold, 2.6);
        Ln(7.5, 11.5, 7.5, 15, F("#88FFFFFF"), 1.0);
        Ln(16.5, 11.5, 16.5, 15, F("#88FFFFFF"), 1.0);
    }

    private void DrawCurbReturn()
    {
        P("M3,21 v-8 a10,10 0 0 1 10,-10 h8", null, EdgeDeep, 1.6);
        P("M7,21 v-6 a6,6 0 0 1 6,-6 h8", null, Accent, 2.1);
        AddDot(new Point(13, 9), Gold, 3);
    }

    private void DrawIntersection()
    {
        P("M8.5,2.5 h7 v19 h-7 z", AsphaltFil, EdgeDeep, 1.1);
        P("M2.5,8.5 h19 v7 h-19 z", AsphaltFil, EdgeDeep, 1.1);
        Ln(12, 3, 12, 8.5, Gold, 1.3);
        Ln(12, 15.5, 12, 21, Gold, 1.3);
        Ln(3, 12, 8.5, 12, Gold, 1.3);
        Ln(15.5, 12, 21, 12, Gold, 1.3);
    }

    private void DrawSuperelevation()
    {
        Ln(2.5, 19, 21.5, 19, EdgeDeep, 1.2);
        P("M3,16 L21,10", AsphaltFil, EdgeDeep, 0);
        P("M3,16 L21,10 L21,13.5 L3,19.5 z", AsphaltFil, EdgeDeep, 1.3);
        P("M6,13.6 L9.4,12.5", null, Gold, 1.6);
        P("M8.3,11.4 L9.8,12.6 L8.6,14.1", null, Gold, 1.4);
    }

    // ===================== pipes =====================
    private void DrawPipeRun(Brush hue)
    {
        // two structures joined by a pipe
        Circ(5, 12, 3.2, Glass, EdgeDeep, 1.4);
        Circ(19, 12, 3.2, Glass, EdgeDeep, 1.4);
        Ln(8.2, 12, 15.8, 12, hue, 3.4);
        Ln(8.2, 10.6, 15.8, 10.6, F("#55FFFFFF"), 0.9);
        AddDot(new Point(5, 12), hue, 2.4);
        AddDot(new Point(19, 12), hue, 2.4);
    }

    private void DrawCatchBasin()
    {
        P("M4,9 h16 v11 h-16 z", AsphaltFil, EdgeDeep, 1.3);
        for (int i = 0; i < 4; i++) Ln(6 + i * 4, 10.5, 6 + i * 4, 18.5, Accent, 1.4);
        // inflow arrows
        Ln(8, 5.5, 8, 8.2, Ice, 1.5); P("M6.7,7 L8,8.4 L9.3,7", null, Ice, 1.3);
        Ln(16, 5.5, 16, 8.2, Ice, 1.5); P("M14.7,7 L16,8.4 L17.3,7", null, Ice, 1.3);
    }

    private void DrawManhole(bool sewer)
    {
        Brush hue = sewer ? F("#8FBF63") : Accent;
        Circ(12, 12, 8, Glass, EdgeDeep, 1.5);
        Circ(12, 12, 4.4, sewer ? G("#B5DE8C", "#6FA345") : AccentFil, hue, 1.4);
        for (int i = 0; i < 6; i++)
        {
            double a = i * Math.PI / 3;
            Ln(12 + Math.Cos(a) * 5.2, 12 + Math.Sin(a) * 5.2, 12 + Math.Cos(a) * 7.2, 12 + Math.Sin(a) * 7.2, EdgeDeep, 1.1);
        }
    }

    private void DrawCulvert()
    {
        P("M2.5,9 h19 v6 h-19 z", Glass, EdgeDeep, 1.3);
        var e1 = new Ellipse { Width = 4, Height = 6, Stroke = Accent, StrokeThickness = 1.5, Fill = AccentSoft };
        Canvas.SetLeft(e1, 0.8); Canvas.SetTop(e1, 9); Root.Children.Add(e1);
        var e2 = new Ellipse { Width = 4, Height = 6, Stroke = Accent, StrokeThickness = 1.5, Fill = AccentSoft };
        Canvas.SetLeft(e2, 19.2); Canvas.SetTop(e2, 9); Root.Children.Add(e2);
        // embankment
        P("M2,20 q5,-3 10,-3 q5,0 10,3", null, F("#C79A5E"), 1.6);
    }

    private void DrawOutfall()
    {
        P("M2.5,7 h9 v7 h-9 z", Glass, EdgeDeep, 1.3);           // pipe
        P("M11.5,5.5 l4,2 v10 l-4,2 z", AsphaltFil, EdgeDeep, 1.3); // headwall
        P("M15.5,13 q3,1.5 6,0.5", null, WaterFil is SolidColorBrush ? Ice : F("#7FD0F5"), 1.8);
        P("M15.5,16 q3,1.5 6,0.5", null, Ice, 1.5);
    }

    private void DrawCleanout()
    {
        Circ(12, 6.5, 3.2, GoldFil, GoldDeep, 1.4);
        Ln(12, 9.5, 12, 16, F("#8FBF63"), 3.2);
        Ln(12, 16, 20, 16, F("#8FBF63"), 3.2);
        Ln(11, 9.8, 11, 15.4, F("#55FFFFFF"), 0.9);
    }

    /// <summary>
    /// Sanitary loading — houses discharging into the main.
    ///
    /// Houses rather than a flow symbol, because what is actually entered is a lot count: the gallons a
    /// day follow from it.
    /// </summary>
    private void DrawSewerLoading()
    {
        // Two houses, the near one in front.
        P("M3,10.5 L7,7 L11,10.5 L11,15 L3,15 Z", GreenFil, F("#5E8F3F"), 1.3);
        P("M9.5,12 L13,9.2 L16.5,12 L16.5,15 L9.5,15 Z", GreenFil, F("#5E8F3F"), 1.3);

        // The services dropping to the main.
        Ln(6.5, 15, 6.5, 18, F("#8FBF63"), 1.4);
        Ln(13, 15, 13, 18, F("#8FBF63"), 1.4);

        // The main, with a flow arrow on it.
        Ln(2.5, 19.5, 21.5, 19.5, F("#8FBF63"), 3);
        Ln(2.5, 18.4, 19, 18.4, F("#55FFFFFF"), 0.9);
        P("M18.5,17.4 L21.8,19.5 L18.5,21.6 Z", GoldFil, GoldDeep, 1);
    }

    /// <summary>
    /// Water demand — the house and the tap it draws through.
    ///
    /// A tap rather than a pipe, because what is entered is what the houses use: the gallons a day
    /// follow from the lot count and the main follows from them.
    /// </summary>
    private void DrawWaterDemand()
    {
        P("M2.5,11 L7,7 L11.5,11 L11.5,16 L2.5,16 Z", IceFil, F("#2F7FC0"), 1.3);

        // The main along the bottom, in water blue.
        Ln(2, 20, 22, 20, F("#5FA8EE"), 3);
        Ln(2, 18.9, 19, 18.9, F("#55FFFFFF"), 0.9);

        // The service up to a tap, with a drop coming off it.
        Ln(16, 20, 16, 11, F("#5FA8EE"), 1.8);
        Ln(16, 11, 20, 11, F("#5FA8EE"), 2.2);
        Ln(14.6, 9.6, 17.4, 9.6, EdgeDeep, 1.8);
        P("M20,13.4 C18.6,15.4 21.4,15.4 20,13.4 Z", IceFil, F("#2F7FC0"), 1);
        AddDot(new Point(20, 14.4), F("#7FC4FF"), 2.2);
    }

    /// <summary>
    /// Pressure — a gauge, because what a pressure system is judged on is a reading in psi.
    ///
    /// A bourdon gauge with its stub, not the storm module's capacity dial: that one answers "how much
    /// of the pipe is used" and this one answers "what is left at the far end", which is the only
    /// question a water main is designed by.
    /// </summary>
    private void DrawPressureGauge()
    {
        // The stub it screws onto.
        Ln(12, 18.5, 12, 21.5, EdgeDeep, 2.6);
        Ln(9.4, 21.5, 14.6, 21.5, EdgeDeep, 2.2);

        Circ(12, 11, 7.2, G("#E8F4FF", "#BBD9F2"), F("#2F7FC0"), 1.6);
        Circ(12, 11, 5.4, null, F("#9FC4E0"), 0.8);

        // The scale, three ticks, and the needle up into the good part of it.
        Ln(7.4, 8.2, 8.6, 8.9, F("#2F7FC0"), 1);
        Ln(12, 6.1, 12, 7.5, F("#2F7FC0"), 1);
        Ln(16.6, 8.2, 15.4, 8.9, F("#2F7FC0"), 1);

        Ln(12, 11, 15.2, 7.9, Red, 1.7);
        AddDot(new Point(12, 11), F("#2F4356"), 2.4);
    }

    /// <summary>Pressure warnings — the hydrant with something wrong at it.</summary>
    private void DrawPressureWarnings()
    {
        // A hydrant: barrel, bonnet and two ports.
        Ln(8, 21, 8, 9.5, F("#D8604E"), 3.4);
        Ln(5.6, 21.6, 10.4, 21.6, F("#A8463A"), 2.2);
        P("M5.4,9.5 L10.6,9.5 L9.4,6.6 L6.6,6.6 Z", RedFil, F("#A8463A"), 1.2);
        Ln(4.4, 13.4, 11.6, 13.4, F("#A8463A"), 1.8);

        // The triangle, bottom right.
        P("M16.4,10.6 L22.6,21 L10.2,21 Z", GoldFil, GoldDeep, 1.3);
        Ln(16.4, 14.2, 16.4, 17.6, F("#3A2C06"), 1.6);
        AddDot(new Point(16.4, 19.4), F("#3A2C06"), 1.7);
    }

    /// <summary>
    /// The supply — a tank, with the head it holds marked and the main leaving it.
    ///
    /// The water line inside it is the point of the icon: what a supply holds is an elevation, and the
    /// pressure anywhere in the system falls out of the ground under that point.
    /// </summary>
    private void DrawWaterSupply()
    {
        Rect(3.5, 4, 11, 10, G("#E8F4FF", "#C9DEF0"), F("#2F7FC0"), 1.4);

        // The water in it, and its surface, which is the grade.
        var water = new System.Windows.Shapes.Rectangle
        {
            Width = 11, Height = 6.6, Fill = G("#8FD4FF", "#3D8FD0"),
        };
        Canvas.SetLeft(water, 3.5); Canvas.SetTop(water, 7.4);
        Root.Children.Add(water);

        Ln(3.5, 7.4, 14.5, 7.4, F("#CFEBFF"), 1.2);
        Ln(16, 7.4, 21.5, 7.4, Gold, 1);
        Ln(21, 7.4, 21, 20, Gold, 1);

        // The main out of the bottom.
        Ln(3.5, 17, 21.5, 17, F("#5FA8EE"), 2.8);
        Ln(9, 14, 9, 17, F("#5FA8EE"), 2);
    }

    /// <summary>
    /// Filling a bay — the boundary with two rows of stalls and the aisle between them.
    ///
    /// The module is the point of the icon: two rows back to back with the aisle down the middle is
    /// the figure a car park is laid out on, and an island at the end of each row because that is
    /// what they cost.
    /// </summary>
    private void DrawParkingField()
    {
        // The ground being filled.
        Rect(2, 3.5, 20, 17, null, F("#8A9099"), 1.2);

        // The upper row, the aisle, the lower row.
        Ln(3.5, 8.5, 20.5, 8.5, Gold, 1.4);
        Ln(3.5, 15.5, 20.5, 15.5, Gold, 1.4);

        for (int i = 0; i < 5; i++)
        {
            double x = 5.5 + i * 3.4;

            Ln(x, 4.5, x, 8.5, GoldDeep, 1);
            Ln(x, 15.5, x, 19.5, GoldDeep, 1);
        }

        Ln(3.5, 4.5, 20.5, 4.5, Gold, 1.1);
        Ln(3.5, 19.5, 20.5, 19.5, Gold, 1.1);

        // The aisle, dashed, because it is a centreline and not a curb.
        var aisle = new Line
        {
            X1 = 3, Y1 = 12, X2 = 21, Y2 = 12,
            Stroke = F("#8A9099"), StrokeThickness = 1,
            StrokeDashArray = new DoubleCollection { 2.4, 2 },
        };
        Root.Children.Add(aisle);

        // An island at the end of each row.
        Rect(2.6, 4.5, 2.6, 4, G("#B7D98F", "#7FB055"), F("#5E8F3F"), 0.9);
        Rect(2.6, 15.5, 2.6, 4, G("#B7D98F", "#7FB055"), F("#5E8F3F"), 0.9);
    }

    /// <summary>
    /// A bicycle rack — the hoop, with a bicycle either side of it.
    ///
    /// Two wheels on each side, because the whole of what the command is about is that an inverted U
    /// is two spaces and not one. A single bicycle on a hoop would draw the mistake.
    /// </summary>
    private void DrawBicycleRack()
    {
        // The hoop: up, over, down.
        P("M7.5,20.5 L7.5,8.5 a4.5,4.5 0 0 1 9,0 L16.5,20.5",
          null, Gold, 2.0);

        // A wheel either side of it, which is the two spaces.
        Circ(4.6, 16.4, 3.0, null, F("#9AA7B6"), 1.4);
        Circ(19.4, 16.4, 3.0, null, F("#9AA7B6"), 1.4);

        // The ground.
        Ln(2, 20.5, 22, 20.5, F("#6F7E8C"), 1.3);
    }

    /// <summary>
    /// An electric vehicle space — the plug, over the stall it stands at.
    ///
    /// A charging lead rather than a lightning bolt, because the command is about a parking space
    /// that has one and not about electricity in general.
    /// </summary>
    private void DrawEvStall()
    {
        // The stall, open at the front the way a stall is struck.
        Ln(3.5, 5, 3.5, 20.5, Gold, 1.6);
        Ln(14.5, 5, 14.5, 20.5, Gold, 1.6);
        Ln(3.5, 5, 14.5, 5, Gold, 1.4);

        // The charger on its post at the head of it.
        Ln(19, 20.5, 19, 12, F("#9AA7B6"), 1.6);
        Rect(16.2, 3.4, 5.6, 8.4, G("#4FB8DC", "#2B7FA3"), F("#9FD6EA"), 1.2);

        // And the plug on its lead, which is what says charging rather than wired.
        Ln(16.2, 7.6, 12.4, 7.6, F("#9FD6EA"), 1.4);
        AddDot(new Point(11.4, 7.6), F("#9FD6EA"), 2.6);

        Ln(2, 20.5, 22, 20.5, F("#6F7E8C"), 1.3);
    }

    /// <summary>
    /// The striping — the paint, which is what the command is about rather than the stalls.
    ///
    /// Three divisions, a hatched bay and a blue symbol: the three kinds of marking a car park has,
    /// and between them the whole of what the takeoff counts. The stalls themselves are only the dark
    /// ground they are painted on.
    /// </summary>
    private void DrawParkingStripe()
    {
        // The pavement.
        Rect(2, 4, 20, 16, G("#4A5058", "#33383F"), F("#8A9099"), 1.2);

        // Three divisions, which is what is actually painted between two stalls.
        for (int i = 0; i < 3; i++)
        {
            double x = 5.5 + i * 5.5;

            Ln(x, 4.5, x, 19.5, Gold, 1.6);
        }

        // The right-hand bay hatched, which is what an access aisle looks like from above.
        Ln(11, 10.5, 16.5, 5, GoldDeep, 1.0);
        Ln(11, 14.5, 16.5, 9, GoldDeep, 1.0);
        Ln(11, 18.5, 16.5, 13, GoldDeep, 1.0);
        Ln(13.5, 19.5, 16.5, 16.5, GoldDeep, 1.0);

        // And the symbol painted in the left-hand one, big enough to read as a symbol.
        Rect(6.1, 8.6, 4.8, 4.8, G("#3E7FC4", "#265C97"), F("#8FB4DC"), 1.1);
    }

    /// <summary>
    /// A sign on its post, with the plaque under it.
    ///
    /// The face is the accessible one because that is the sign the command exists for: 502.6 asks for
    /// one at every accessible space, and the plaque under it is the van space saying so. Drawn as a
    /// post and a face rather than as a plan symbol, because a sign is the one thing in a parking plan
    /// that is not flat.
    /// </summary>
    private void DrawParkingSign()
    {
        // The post.
        Ln(12, 22, 12, 15.5, F("#9AA7B6"), 1.8);

        // The face.
        Rect(7.3, 2.3, 9.4, 10.4, G("#3E7FC4", "#265C97"), F("#8FB4DC"), 1.2);

        // The figure on it: a head, a body and a wheel, which is as much of the symbol as 26 px
        // holds. The three are kept apart on purpose — overlapped they read as one blob.
        AddDot(new Point(10.6, 4.9), F("#FFFFFF"), 2.2);
        Ln(10.9, 6.2, 12.6, 8.2, F("#FFFFFF"), 1.5);
        Circ(12.9, 9.7, 2.2, null, F("#FFFFFF"), 1.4);

        // And the plaque.
        Rect(8.3, 13.2, 7.4, 2.6, G("#D9DEE5", "#AEB7C2"), F("#78828F"), 1.0);
    }

    /// <summary>
    /// The fire lane — drawn as the corner, because the corner is the thing nobody checks.
    ///
    /// A lane in plan is a pair of lines and says nothing; what decides whether an engine can use it
    /// is whether the corner can be rounded, and that is a radius against a leg. So the icon is the
    /// corner: two red edges turning through a square, the arc struck inside them, and the tangent
    /// point marked back along the leg where the arc has to start. That tick is the whole of it —
    /// a square corner costs a whole radius of tangent at each end, and a lane with short legs has
    /// nowhere to put it.
    /// </summary>
    private void DrawFireLane()
    {
        var red = F("#E05C4A");
        var deep = F("#A83828");

        // The two edges of the lane, turning a square corner: in from the west, out to the south.
        P("M1.8,7 L15.4,7 L15.4,21.8", null, red, 1.9);
        P("M1.8,14.6 L8,14.6 L8,21.8", null, red, 1.9);

        // The arc an engine actually drives, struck inside the corner between the two tangent
        // points. Its radius is the gap between the edges, which is what a turning radius is.
        P("M8,7 A6.6,6.6 0 0 1 15.4,14.6", null, Gold, 1.6);

        // And the tangent point, ticked back along the leg: where the arc has to begin, and the
        // thing a square corner has no room for.
        AddDot(new Point(8, 7), Gold, 3);
        Ln(8, 3.6, 8, 7, GoldDeep, 1.1);
        Ln(6.6, 3.6, 9.4, 3.6, GoldDeep, 1.1);

        // The legend on the pavement, reduced to the bar it reads as at this size.
        Rect(16.9, 3.2, 5.3, 2.1, G("#E8705E", "#C04734"), deep, 0.9);
    }

    /// <summary>
    /// What the markings are made of — drawn in section, because the difference is a thickness.
    ///
    /// In plan a stripe is a stripe whatever it is struck in, which is exactly the trouble: the same
    /// four-inch line is fifteen mils of paint or a hundred and twenty-five of thermoplastic, eight
    /// times the material for the same drawing. So the icon is the section nobody draws — two
    /// films on one piece of paving, to scale with each other — and the roll end beside them for
    /// the third material, which has no thickness at all and is bought by the foot.
    /// </summary>
    private void DrawMarkingMaterial()
    {
        // The paving, in section, with enough hatch to say that is what it is.
        Ln(1.6, 16.6, 22.4, 16.6, F("#8A9099"), 1.3);

        for (int i = 0; i < 6; i++)
        {
            double x = 2.6 + i * 3.4;

            Ln(x, 16.6, x - 1.6, 19.6, F("#5A6068"), 1.0);
        }

        // Fifteen mils of paint: a film so thin it is a line, which is the honest drawing of it.
        Rect(3.4, 15.5, 6.6, 1.1, G("#F5D27A", "#D8A93F"), GoldDeep, 0.9);

        // And a hundred and twenty-five of thermoplastic beside it, to scale: eight and a third
        // times the film, which at this size is the whole of what there is to say.
        Rect(12.2, 7.4, 6.6, 9.2, G("#F5B840", "#C8820F"), GoldDeep, 1.0);

        // The height of it, ticked, because the thickness is the quantity.
        Ln(20.6, 7.4, 20.6, 16.6, F("#9AA7B6"), 0.9);
        Ln(19.6, 7.4, 21.6, 7.4, F("#9AA7B6"), 0.9);
        Ln(19.6, 16.6, 21.6, 16.6, F("#9AA7B6"), 0.9);

        // And the roll end: the third material, which is bought by the foot and not by the film.
        Circ(5.6, 4.4, 3.4, G("#4A5058", "#33383F"), F("#8A9099"), 1.1);
        Circ(5.6, 4.4, 1.2, F("#6C7480"), F("#9AA7B6"), 0.9);
    }

    /// <summary>
    /// The reach to the charger — drawn in elevation, because the reach is a height.
    ///
    /// In plan a charger is a box, and a box says nothing: the whole question is whether somebody in
    /// a chair can work the thing, and that is two dimensions in section. So the icon is the section
    /// — the unit, its controls, the base somebody has to reach across, and the reach itself
    /// struck over the base to the controls, which is the one line that cannot be drawn in plan.
    /// </summary>
    private void DrawEvReach()
    {
        // The ground, and the pedestal standing on it.
        Ln(1.8, 21.2, 22.2, 21.2, F("#6C7480"), 1.2);
        Rect(14, 4, 6.4, 17.2, G("#4A5058", "#33383F"), F("#8A9099"), 1.2);

        // The operable part, which is the thing the reach is to.
        Rect(15.1, 5.8, 4.2, 4.4, G("#6AD0C8", "#3E9A94"), F("#8FE0DA"), 1.0);

        // And what is in the way: the pedestal's own base, which is the obstruction nobody counts
        // and the one that drops forty-eight inches to forty-four.
        Rect(8.2, 16.8, 6, 4.4, G("#5A6068", "#3E434A"), F("#8A9099"), 1.1);

        // The reach, struck over the obstruction to the controls.
        P("M3.4,15.6 Q6.6,6.2 14.4,8.1", null, Gold, 1.5);
        P("M14.9,8.2 L11.5,6.5 L12.6,10 Z", Gold, GoldDeep, 1.0);

        // And the height it is all about, ticked off the ground.
        Ln(3.4, 15.6, 3.4, 21.2, GoldDeep, 1.0);
        Ln(2.2, 21.2, 4.6, 21.2, GoldDeep, 1.0);
    }

    /// <summary>
    /// The accessible route — drawn as a ramp, because that is the thing worth a button.
    ///
    /// In plan a route is a line, and a line says nothing: the whole question is which side of one in
    /// twenty it falls on. So the icon is the answer rather than the question, in section - a landing,
    /// a run, a landing, and the handrail that comes with them. Somebody looking at it knows what the
    /// command is for, which a line between two rectangles would not tell them.
    /// </summary>
    private void DrawAccessibleRoute()
    {
        // The ground it sits on.
        Ln(1.8, 21.4, 22.2, 21.4, F("#6C7480"), 1.2);

        // Landing, run, landing - the three pieces a ramp is, in one profile.
        P("M2.6,19.2 L7.4,19.2 L16,10 L21.4,10 L21.4,21.4 L2.6,21.4 Z",
          G("#4A5058", "#33383F"), F("#8A9099"), 1.2);

        // The slope itself, struck over the run so the pitch reads at 26 px.
        Ln(7.4, 19.2, 16, 10, Gold, 1.4);

        // And the handrail, which is what a ramp has and a walk does not: a rail over the run, over
        // the landing at the top, and the posts carrying it.
        Ln(4.2, 16.1, 7.4, 16.1, Gold, 1.1);
        Ln(7.4, 16.1, 16, 6.9, Gold, 1.1);
        Ln(16, 6.9, 20.8, 6.9, Gold, 1.1);

        foreach (var post in new[]
                 {
                     (4.2, 19.2, 16.1), (7.4, 19.2, 16.1),
                     (16.0, 10.0, 6.9), (20.8, 10.0, 6.9),
                 })
            Ln(post.Item1, post.Item2, post.Item1, post.Item3, GoldDeep, 1.0);
    }

    /// <summary>
    /// A drive aisle — the pavement between two rows, with the arrow that says which way.
    ///
    /// The aisle is the subject here and not the stalls, so it is the band across the middle: two curb
    /// lines, a dashed centreline because a centreline is what gets drawn, and the arrow a one-way
    /// aisle is marked with. The stalls are reduced to the stripes between them, which is all they are
    /// to an aisle.
    /// </summary>
    private void DrawParkingAisle()
    {
        // The aisle, as a band of pavement between its two curbs.
        Rect(2, 9, 20, 6, G("#4A5058", "#33383F"), F("#8A9099"), 1.2);

        // The stalls either side of it.
        for (int i = 0; i < 6; i++)
        {
            double x = 3.4 + i * 3.44;

            Ln(x, 3.5, x, 9, GoldDeep, 1.1);
            Ln(x, 15, x, 20.5, GoldDeep, 1.1);
        }

        Ln(2, 3.5, 22, 3.5, Gold, 1.2);
        Ln(2, 20.5, 22, 20.5, Gold, 1.2);

        // The centreline, dashed, because that is what an aisle is drawn as.
        var centre = new Line
        {
            X1 = 2.5, Y1 = 12, X2 = 21.5, Y2 = 12,
            Stroke = F("#8A9099"), StrokeThickness = 1,
            StrokeDashArray = new DoubleCollection { 2.2, 1.8 },
        };
        Root.Children.Add(centre);

        // And the arrow, which is the whole of what a one-way aisle's marking says.
        P("M14,9.4 L19.5,12 L14,14.6 L14,12.8 L5,12.8 L5,11.2 L14,11.2 Z", Gold, GoldDeep, 1.1);
    }

    /// <summary>
    /// The entrance — the one point on the building that 208.3.1 measures from.
    ///
    /// A doorway with the route arriving at it, rather than a building: what the command records is
    /// where people arrive, and everything that follows is measured from that point.
    /// </summary>
    private void DrawParkingEntrance()
    {
        // The wall the door is in.
        Rect(14.5, 2, 7.5, 20, G("#D9DEE5", "#AEB7C2"), F("#78828F"), 1.3);

        // The doorway, standing open, with the handle on the swinging edge.
        Rect(14.5, 6.5, 5, 15.5, G("#3A4049", "#20242B"), F("#78828F"), 1.2);
        Ln(18, 8, 18, 20.5, F("#78828F"), 0.9);
        AddDot(new Point(16.6, 14), Gold, 2.0);

        // And the way in, which is the whole of what the command records.
        P("M2,10.6 L9.5,10.6 L9.5,7.2 L14,12.6 L9.5,18 L9.5,14.6 L2,14.6 Z", Gold, GoldDeep, 1.2);
    }

    /// <summary>
    /// Parking uses — the building, with the stalls it owes counted off beside it.
    ///
    /// A building and a count, because that is what the command is about: the ordinance owes stalls per
    /// square foot of floor, and the floor is the thing being entered.
    /// </summary>
    private void DrawParkingUse()
    {
        // The building.
        Rect(2.5, 6, 10, 15, G("#D9DEE5", "#AEB7C2"), F("#78828F"), 1.3);
        Ln(4.5, 9, 10.5, 9, F("#78828F"), 0.9);
        Ln(4.5, 12, 10.5, 12, F("#78828F"), 0.9);
        Ln(4.5, 15, 10.5, 15, F("#78828F"), 0.9);

        // Three stalls counted off beside it.
        for (int i = 0; i < 3; i++)
        {
            double y = 7.5 + i * 4.6;

            Ln(15, y, 21.5, y, Gold, 1.4);
            Ln(15, y + 4.6, 21.5, y + 4.6, Gold, 1.4);
            Ln(15, y, 15, y + 4.6, GoldDeep, 1.1);
        }
    }

    /// <summary>
    /// The slope over a stall — the stall in plan with the fall arrow across it.
    ///
    /// Across it on the diagonal, which is the whole point: the limit is on the steepest direction, and
    /// a stall inside the limit along and across can be outside it on the diagonal.
    /// </summary>
    private void DrawParkingSlope()
    {
        Rect(3, 4.5, 15, 15, Glass, Gold, 1.4);

        // The two components, light, and the resultant over them.
        Ln(4.5, 6, 16.5, 6, F("#6F7885"), 1);
        Ln(4.5, 6, 4.5, 18, F("#6F7885"), 1);

        Ln(4.5, 6, 16.5, 18, Red, 1.8);
        P("M13.4,16.2 L17,18.6 L14.6,15 Z", RedFil, Red, 0.9);

        // And the figure it is judged against.
        Ln(19.5, 5, 19.5, 19, EdgeDeep, 1);
        Ln(18.2, 5, 20.8, 5, EdgeDeep, 1.4);
        Ln(18.2, 19, 20.8, 19, EdgeDeep, 1.4);
    }

    /// <summary>Parking warnings — the accessible symbol with something wrong beside it.</summary>
    private void DrawParkingWarnings()
    {
        // The accessible symbol, read as a seated figure: head, back, wheel.
        Circ(7.5, 5.5, 2, AccentFil, AccentDeep, 1.1);
        Ln(7.5, 8, 7.5, 13, Accent, 2.2);
        Ln(7.5, 13, 12, 13, Accent, 2);
        Circ(7.5, 15.5, 4.6, null, Accent, 1.6);

        // The triangle, bottom right.
        P("M16.4,10.6 L22.6,21 L10.2,21 Z", GoldFil, GoldDeep, 1.3);
        Ln(16.4, 14.2, 16.4, 17.6, F("#3A2C06"), 1.6);
        AddDot(new Point(16.4, 19.4), F("#3A2C06"), 1.7);
    }

    /// <summary>
    /// Laying a water main — the main in plan with a valve and a hydrant on it.
    ///
    /// In plan rather than in section, because that is what the command decides: a pressure main has no
    /// grade to draw, and what it lays out is where the valves, the hydrants and the bends go.
    /// </summary>
    private void DrawWaterRun()
    {
        // The main, turning a corner where a bend would go.
        P("M2.5,16.5 L13,16.5 L13,5.5", null, F("#5FA8EE"), 3);
        P("M2.5,15.4 L11.9,15.4", null, F("#55FFFFFF"), 0.9);

        // The bend at the corner.
        Circ(13, 16.5, 2.1, G("#B7D9F5", "#7FB5E0"), F("#2F7FC0"), 1.3);

        // A gate valve on the straight.
        AddFace(new[] { new Point(6, 13.6), new Point(6, 19.4), new Point(8.6, 16.5) },
                AccentFil, AccentDeep, 1.1, false);
        AddFace(new[] { new Point(8.6, 13.6), new Point(8.6, 19.4), new Point(6, 16.5) },
                AccentFil, AccentDeep, 1.1, false);

        // And a hydrant up the branch.
        Ln(13, 8.5, 13, 5.5, F("#D8604E"), 2.6);
        Ln(11.2, 4.8, 14.8, 4.8, F("#A8463A"), 2);
        Ln(20, 16.5, 20, 9, F("#5FA8EE"), 1.6);
        Ln(13, 16.5, 20, 16.5, F("#5FA8EE"), 3);
        Ln(18.4, 8.2, 21.6, 8.2, F("#A8463A"), 1.8);
        Ln(20, 9, 20, 6.6, F("#D8604E"), 2.6);
    }

    /// <summary>
    /// Laying a run — the street in section, with the manholes stepping down it.
    ///
    /// In section rather than in plan, because what the command decides is the invert at every one of
    /// them: the ground along the top, the pipe stepping down under it, and a riser at each structure.
    /// </summary>
    private void DrawSewerRun()
    {
        // The ground.
        P("M2,6 L22,9", null, F("#8A9099"), 1.2);

        // Three manhole risers, getting shallower as the ground comes down to meet the pipe.
        Ln(5, 6.6, 5, 15.2, EdgeDeep, 2.6);
        Ln(12.5, 9.3, 12.5, 16.6, EdgeDeep, 2.6);
        Ln(20, 12, 20, 18, EdgeDeep, 2.6);

        // Their lids.
        Ln(3.4, 6.6, 6.6, 6.6, Edge, 1.8);
        Ln(10.9, 9.3, 14.1, 9.3, Edge, 1.8);
        Ln(18.4, 12, 21.6, 12, Edge, 1.8);

        // The pipe, stepping down through each one.
        Ln(5, 15.2, 12.5, 16.6, F("#8FBF63"), 2.8);
        Ln(12.5, 16.6, 20, 18, F("#8FBF63"), 2.8);
        P("M4.6,19.6 L7,19.6 L5.8,21.4 Z", GoldFil, GoldDeep, 0.9);
    }

    /// <summary>
    /// A service lateral — the house, the cleanout, and the wye in the main.
    ///
    /// The wye is the point of the icon: a lateral joins the main at a fitting put in for it, above the
    /// invert, and that is what the command actually builds.
    /// </summary>
    private void DrawSewerLateral()
    {
        P("M2.5,9 L6.5,5.5 L10.5,9 L10.5,13.5 L2.5,13.5 Z", GreenFil, F("#5E8F3F"), 1.3);

        // The cleanout at the property line.
        Circ(12.6, 12.4, 1.5, GoldFil, GoldDeep, 1.1);

        // The lateral down to the main, and the wye it lands in.
        Ln(12.6, 13.9, 17.4, 17.6, F("#8FBF63"), 2);

        Ln(2.5, 20, 22, 20, F("#8FBF63"), 3);
        Ln(2.5, 18.9, 20, 18.9, F("#55FFFFFF"), 0.9);
        P("M15.6,20 L18.4,16.6 L19.9,17.6 Z", F("#B7D98F"), F("#5E8F3F"), 1);
    }

    /// <summary>
    /// Sanitary analysis — the pipe in section with the water at a depth in it.
    ///
    /// In section, because the sanitary question is how full rather than how much: half the bore is the
    /// limit on a small main, and the limit is a depth. A capacity dial would have been the storm icon
    /// again and would have said the wrong thing.
    /// </summary>
    private void DrawSewerAnalyse()
    {
        Circ(11, 12, 8.4, Glass, EdgeDeep, 1.6);

        // The water, a bit under half full, clipped to the bore.
        var water = new Path
        {
            Data = Geometry.Parse("M2.6,13.6 A8.4,8.4 0 0 0 19.4,13.6 Z"),
            Fill = G("#8FD4FF", "#3D8FD0"),
            Stroke = F("#2F7FC0"),
            StrokeThickness = 1.1,
        };
        Root.Children.Add(water);

        // The surface, marked across as a level.
        Ln(2.6, 13.6, 19.4, 13.6, F("#CFEBFF"), 1.1);

        // The depth being measured, which is the figure the criterion is about.
        Ln(11, 13.6, 11, 20.4, Gold, 1.3);
        Ln(9.3, 20.4, 12.7, 20.4, Gold, 1.6);
        Ln(9.3, 13.6, 12.7, 13.6, Gold, 1.6);
    }

    /// <summary>Sanitary warnings — the manhole lid with something wrong under it.</summary>
    private void DrawSewerWarnings()
    {
        Circ(10, 11, 7.4, G("#9AA7B6", "#6C7784"), F("#5A6472"), 1.5);
        Circ(10, 11, 4.3, null, F("#4D5663"), 1.1);
        Ln(4.4, 11, 15.6, 11, F("#5A6472"), 1.1);

        // The triangle, bottom right so the lid still reads as a lid.
        P("M16.4,10.6 L22.6,21 L10.2,21 Z", GoldFil, GoldDeep, 1.3);
        Ln(16.4, 14.2, 16.4, 17.6, F("#3A2C06"), 1.6);
        AddDot(new Point(16.4, 19.4), F("#3A2C06"), 1.7);
    }

    private void DrawValve()
    {
        // butterfly valve symbol
        AddFace(new[] { new Point(6, 7.5), new Point(6, 16.5), new Point(12, 12) }, AccentFil, AccentDeep, 1.4, false);
        AddFace(new[] { new Point(18, 7.5), new Point(18, 16.5), new Point(12, 12) }, AccentFil, AccentDeep, 1.4, false);
        Ln(2.5, 12, 6, 12, F("#F09A55"), 2.6);
        Ln(18, 12, 21.5, 12, F("#F09A55"), 2.6);
        Ln(12, 12, 12, 5.5, EdgeDeep, 1.5);
        Ln(9.5, 4.6, 14.5, 4.6, EdgeDeep, 2.0);
    }

    private void DrawHydrant()
    {
        P("M9.5,9 h5 v9 h-5 z", RedFil, F("#9E3327"), 1.3);
        P("M8.5,6.5 h7 v2.5 h-7 z", RedFil, F("#9E3327"), 1.3);
        Circ(12, 5, 1.8, RedFil, F("#9E3327"), 1.2);
        Ln(6.5, 12.5, 9.5, 12.5, F("#9E3327"), 2.2);
        Ln(14.5, 12.5, 17.5, 12.5, F("#9E3327"), 2.2);
        P("M7,20.5 h10", null, EdgeDeep, 1.6);
    }

    private void DrawFitting()
    {
        // tee
        Ln(2.5, 9, 21.5, 9, F("#F09A55"), 3.4);
        Ln(12, 9, 12, 20.5, F("#F09A55"), 3.4);
        Ln(2.5, 7.7, 21.5, 7.7, F("#55FFFFFF"), 0.9);
        AddDot(new Point(12, 9), Gold, 3.6);
    }

    // ===================== parking =====================
    private void DrawParking(bool accessible)
    {
        P("M3,4 h18 v16 h-18 z", AsphaltFil, EdgeDeep, 1.2);
        Ln(9, 4.5, 9, 19.5, White, 1.5);
        Ln(15, 4.5, 15, 19.5, White, 1.5);
        if (accessible)
        {
            // wheelchair mark in the middle bay
            Circ(12, 8.5, 1.5, White, null, 0);
            P("M12,10.4 v3.2 h2.6", null, White, 1.5);
            Circ(11.6, 15.4, 2.6, null, White, 1.4);
        }
        else
        {
            Ln(12, 7, 12, 17, Gold, 1.4);
            P("M10.4,15.4 L12,17.2 L13.6,15.4", null, Gold, 1.3);
        }
    }

    private void DrawIsland()
    {
        P("M5,15 q0,-7 7,-7 q7,0 7,7 q0,5 -7,5 q-7,0 -7,-5 z", G("#8FBF63", "#5C8A3A"), F("#456B29"), 1.4);
        Ln(12, 12, 12, 7, F("#6E4E24"), 1.6);
        Circ(12, 5.5, 2.6, G("#9BD16F", "#5F9A3E"), F("#456B29"), 1.2);
        Ln(4, 20.5, 20, 20.5, EdgeDeep, 1.3);
    }

    private void DrawWheelStop()
    {
        P("M4,12 h16 a1.6,1.6 0 0 1 1.6,1.6 v3 a1.6,1.6 0 0 1 -1.6,1.6 h-16 a1.6,1.6 0 0 1 -1.6,-1.6 v-3 a1.6,1.6 0 0 1 1.6,-1.6 z",
          G("#B9C0C9", "#7E8794"), EdgeDeep, 1.3);
        Ln(3, 12.8, 21, 12.8, F("#66FFFFFF"), 1.0);
        AddDot(new Point(7.5, 15.1), F("#4A5058"), 2.2);
        AddDot(new Point(16.5, 15.1), F("#4A5058"), 2.2);
        Ln(3, 20.5, 21, 20.5, EdgeDeep, 1.2);
    }

    // ===================== file icons =====================
    /// <summary>A page with a folded corner, plus an optional motif.</summary>
    private void DrawFile(string motif)
    {
        P("M6,3 h8 l5,5 v13 a1,1 0 0 1 -1,1 h-12 a1,1 0 0 1 -1,-1 v-17 a1,1 0 0 1 1,-1 z", Glass, Edge, 1.4);
        P("M14,3 v5 h5", null, Edge, 1.3);
        switch (motif)
        {
            case "new":
                Ln(11.5, 12, 11.5, 18, Accent, 1.7);
                Ln(8.5, 15, 14.5, 15, Accent, 1.7);
                break;
            case "close":
                Ln(9, 13, 14.5, 18.5, Red, 1.8);
                Ln(14.5, 13, 9, 18.5, Red, 1.8);
                break;
            case "wrench":
                P("M9.5,18.5 l4.5,-4.5 M13.2,13.2 a2.4,2.4 0 1 1 2.6,2.6 l-1.3,-1.3 z", null, Accent, 1.6);
                break;
        }
    }

    // ===================== drawing utilities =====================
    // Purge throws away what nothing points at, Audit reports faults and changes nothing, and
    // Recover is Audit with the faults put right. So the three share a page and differ in what is
    // happening to it: a dashed page going in the basket, a page under a glass with a fault on it,
    // and the same fault turned into a tick.

    /// <summary>A basket, and a page nothing is using falling into it - dashed, because the
    /// thing being thrown away is a layer or a group with nothing on it.</summary>
    private void DrawPurge()
    {
        // the unused page, on its way in
        var gone = new Path
        {
            Data = Geometry.Parse("M8.5,2.5 h5.5 l3,3 v5 h-8.5 z"),
            Fill = Glass, Stroke = Red, StrokeThickness = 1.2,
            StrokeDashArray = new DoubleCollection { 2, 1.5 },
            StrokeLineJoin = PenLineJoin.Round
        };
        Root.Children.Add(gone);

        // basket: lid, body, and the staves that say it is a basket and not a box
        Ln(4.5, 12.5, 19.5, 12.5, EdgeDeep, 1.6);
        P("M6,12.5 l1.2,8.4 a1,1 0 0 0 1,0.85 h7.6 a1,1 0 0 0 1,-0.85 l1.2,-8.4 z",
          Glass, EdgeDeep, 1.3);
        Ln(9.6, 14.3, 10.1, 19.6, EdgeDeep, 1.0);
        Ln(12.0, 14.3, 12.0, 19.6, EdgeDeep, 1.0);
        Ln(14.4, 14.3, 13.9, 19.6, EdgeDeep, 1.0);
    }

    /// <summary>A page under a magnifier with a fault found on it. Gold, because an audit
    /// reports and changes nothing.</summary>
    private void DrawAudit()
    {
        P("M4,2.5 h8 l4,4 v10.5 a1,1 0 0 1 -1,1 h-11 a1,1 0 0 1 -1,-1 v-13.5 a1,1 0 0 1 1,-1 z",
          Glass, Edge, 1.3);
        P("M12,2.5 v4 h4", null, Edge, 1.2);
        Ln(5.5, 9, 11, 9, Edge, 1.0);
        Ln(5.5, 11.5, 9.5, 11.5, Edge, 1.0);

        // the fault
        P("M8.6,14.2 l2.4,4.2 h-4.8 z", GoldFil, GoldDeep, 1.1);
        Ln(8.6, 15.6, 8.6, 16.9, GoldDeep, 1.0);

        // the glass over it
        Circ(15.5, 14.5, 4.6, null, Gold, 1.7);
        Ln(18.9, 17.9, 21.8, 20.8, GoldDeep, 2.0);
    }

    /// <summary>The same page, the fault put right: a tick where the warning was, and the
    /// arrow that says it was turned back into something usable.</summary>
    private void DrawRecover()
    {
        P("M4,2.5 h8 l4,4 v10.5 a1,1 0 0 1 -1,1 h-11 a1,1 0 0 1 -1,-1 v-13.5 a1,1 0 0 1 1,-1 z",
          Glass, Edge, 1.3);
        P("M12,2.5 v4 h4", null, Edge, 1.2);
        Ln(5.5, 9, 11, 9, Edge, 1.0);
        Ln(5.5, 11.5, 9.5, 11.5, Edge, 1.0);

        // round again, counter-clockwise, with the head at the open end
        P("M16.6,19.4 a6,6 0 1 0 -5.1,-9.9", null, Green, 1.9);
        P("M11.2,12.9 l0.3,-3.4 l3.4,0.5", null, Green, 1.9);

        // put right
        P("M13.1,15.6 l1.9,2.1 l3.6,-4.4", null, Green, 2.0);
    }

    private void DrawFolder()
    {
        P("M3,7 h6 l2,2.4 h10 a1,1 0 0 1 1,1 v9.6 a1,1 0 0 1 -1,1 h-18 a1,1 0 0 1 -1,-1 v-12 a1,1 0 0 1 1,-1 z",
          Glass, Edge, 1.4);
        Ln(3.5, 12.5, 20.5, 12.5, Accent, 1.2);
    }

    private void DrawFloppy(bool asCopy)
    {
        P("M4,4 h13 l3,3 v13 a1,1 0 0 1 -1,1 h-15 a1,1 0 0 1 -1,-1 v-15 a1,1 0 0 1 1,-1 z", Glass, Edge, 1.4);
        // label + shutter
        var lbl = new Rectangle { Width = 9, Height = 6, Stroke = Edge, StrokeThickness = 1.1, Fill = AccentFil };
        Canvas.SetLeft(lbl, 7.5); Canvas.SetTop(lbl, 13.5);
        Root.Children.Add(lbl);
        var sh = new Rectangle { Width = 7, Height = 4.5, Stroke = Edge, StrokeThickness = 1.1, Fill = Glass };
        Canvas.SetLeft(sh, 8.5); Canvas.SetTop(sh, 5);
        Root.Children.Add(sh);
        if (asCopy) DrawBadge("plus");
    }

    /// <summary>Page with an arrow — out of the page for export, into it for import.</summary>
    private void DrawFileArrow(bool outward)
    {
        P("M6,3 h8 l5,5 v13 a1,1 0 0 1 -1,1 h-12 a1,1 0 0 1 -1,-1 v-17 a1,1 0 0 1 1,-1 z", Glass, Edge, 1.4);
        P("M14,3 v5 h5", null, Edge, 1.3);
        if (outward)
        {
            Ln(11.5, 18, 11.5, 11.5, Accent, 1.8);
            P("M8.6,14 L11.5,11 L14.4,14", null, Accent, 1.7);
        }
        else
        {
            Ln(11.5, 11, 11.5, 17.5, Accent, 1.8);
            P("M8.6,15 L11.5,18 L14.4,15", null, Accent, 1.7);
        }
    }

    private void DrawPublish()
    {
        P("M4,13 h16 a1,1 0 0 1 1,1 v6 a1,1 0 0 1 -1,1 h-16 a1,1 0 0 1 -1,-1 v-6 a1,1 0 0 1 1,-1 z", Glass, Edge, 1.3);
        Ln(12, 11.5, 12, 3.5, Accent, 1.9);
        P("M8.6,6.8 L12,3.2 L15.4,6.8", null, Accent, 1.8);
        AddDot(new Point(18, 17), Gold, 2);
    }

    private void DrawExit()
    {
        // door with an arrow leaving it
        P("M4,3.5 h8 a1,1 0 0 1 1,1 v15 a1,1 0 0 1 -1,1 h-8 a1,1 0 0 1 -1,-1 v-15 a1,1 0 0 1 1,-1 z", Glass, Edge, 1.4);
        AddDot(new Point(10.5, 12), Edge, 1.8);
        Ln(14, 12, 21, 12, Red, 1.9);
        P("M18,8.8 L21.3,12 L18,15.2", null, Red, 1.8);
    }

    /// <summary>Curved arrow — left for undo, mirrored right for redo.</summary>
    private void DrawUndoRedo(bool redo)
    {
        if (redo)
        {
            P("M18.5,17.5 a7.5,7.5 0 1 0 -6.5,-11", null, AccentDeep, 3.6);
            P("M18.5,17.5 a7.5,7.5 0 1 0 -6.5,-11", null, Accent, 2.1);
            P("M15.6,3.2 L18.9,6.5 L15.4,9.6", null, Accent, 2.1);
        }
        else
        {
            P("M5.5,17.5 a7.5,7.5 0 1 1 6.5,-11", null, AccentDeep, 3.6);
            P("M5.5,17.5 a7.5,7.5 0 1 1 6.5,-11", null, Accent, 2.1);
            P("M8.4,3.2 L5.1,6.5 L8.6,9.6", null, Accent, 2.1);
        }
    }

    private void DrawRecent()
    {
        Circ(12, 12, 8, Glass, Edge, 1.5);
        P("M12,7 v5.4 l3.8,2.2", null, Accent, 1.8);
    }

    /// <summary>Unit conversion between architectural (inches) and engineering (feet).</summary>
    private void DrawArchConvert(bool toArch)
    {
        // little building = architectural
        P("M3,20 v-8 l4.5,-3.4 l4.5,3.4 v8 z", Glass, Edge, 1.3);
        Ln(5.2, 20, 5.2, 16.4, Edge, 1.1);
        Ln(9.8, 20, 9.8, 16.4, Edge, 1.1);
        // ruler = engineering
        P("M14.5,20 h6.5 v-4 h-6.5 z", Glass, Edge, 1.3);
        Ln(16.2, 20, 16.2, 18, Edge, 1);
        Ln(17.8, 20, 17.8, 17, Edge, 1);
        Ln(19.4, 20, 19.4, 18, Edge, 1);
        // conversion arrow
        if (toArch)
        {
            Ln(19, 9, 12, 9, Accent, 1.8);
            P("M14.6,6.4 L12,9 L14.6,11.6", null, Accent, 1.7);
            var t = new TextBlock { Text = "×12", FontSize = 6.6, Foreground = Gold, FontWeight = FontWeights.Bold };
            Canvas.SetLeft(t, 12.6); Canvas.SetTop(t, 1.2);
            Root.Children.Add(t);
        }
        else
        {
            Ln(5, 9, 12, 9, Accent, 1.8);
            P("M9.4,6.4 L12,9 L9.4,11.6", null, Accent, 1.7);
            var t = new TextBlock { Text = "÷12", FontSize = 6.6, Foreground = Gold, FontWeight = FontWeights.Bold };
            Canvas.SetLeft(t, 5.4); Canvas.SetTop(t, 1.2);
            Root.Children.Add(t);
        }
    }

    // ===================== sheet icons =====================
    private Rectangle Paper(double x, double y, double w, double h, Brush? fill = null, double th = 1.4)
    {
        var r = new Rectangle { Width = w, Height = h, Stroke = Edge, StrokeThickness = th, Fill = fill ?? Glass };
        Canvas.SetLeft(r, x); Canvas.SetTop(r, y);
        Root.Children.Add(r);
        return r;
    }

    private void DrawSheet(bool plus)
    {
        Paper(4, 3, 16, 18);
        // title block strip down the right edge
        var tb = new Rectangle { Width = 4, Height = 15, Stroke = Edge, StrokeThickness = 1, Fill = AccentFil };
        Canvas.SetLeft(tb, 15); Canvas.SetTop(tb, 4.5);
        Root.Children.Add(tb);
        Ln(6, 7, 13.5, 7, Accent, 1.2);
        Ln(6, 10, 13.5, 10, Accent, 1.2);
        Ln(6, 13, 11, 13, Accent, 1.2);
        if (plus) DrawBadge("plus");
    }

    /// <summary>
    /// The rest of the Sheets tab. Each one is the paper or a viewport with the tool
    /// laid over it, so the family reads together.
    /// </summary>
    /// <summary>
    /// The View tab. The camera icons share one shaded cube with the face you would be
    /// looking at picked out, so the family reads as a set of directions.
    /// </summary>
    private void DrawViewTool(string variant)
    {
        switch (variant)
        {
            // The face you would be looking at is filled solid and the other two are
            // left as faint glass, or all four icons read as the same grey cube.
            // The model turned to face you, one of a set with Front and Right: the
            // face you would be looking at filled solid and an arrow coming in at it.
            case "ViewTop":
                IsoBox(12, 13, 7.5, AccentFil, F("#18C9CFD6"), F("#18C9CFD6"), 1.2);
                Ln(12, 2.5, 12, 6, Gold, 1.6); P("M9.9,4.4 L12,6.5 L14.1,4.4", null, Gold, 1.4);
                break;

            // Plan is not one of that set. It is not the model turned any way at all —
            // it is the drawing, so it is drawn as one: a sheet, ruled, with north on it.
            case "ViewPlan":
                P("M4,4.5 L20,4.5 L20,19.5 L4,19.5 Z", G("#FF3A4150", "#FF262B34"), Edge, 1.2);
                Ln(4, 9.5, 20, 9.5, F("#33C9CFD6"), 1.0);
                Ln(4, 14.5, 20, 14.5, F("#33C9CFD6"), 1.0);
                Ln(9.3, 4.5, 9.3, 19.5, F("#33C9CFD6"), 1.0);
                Ln(14.6, 4.5, 14.6, 19.5, F("#33C9CFD6"), 1.0);
                P("M17.4,16.9 L17.4,10.4", null, Gold, 1.5);
                P("M15.9,11.9 L17.4,10.2 L18.9,11.9", null, Gold, 1.4);
                break;
            case "ViewFront":
                IsoBox(12, 13, 7.5, F("#18C9CFD6"), AccentFil, F("#18C9CFD6"), 1.2);
                Ln(4, 21.5, 7.4, 20, Gold, 1.6); P("M6.2,17.9 L7.9,19.8 L6.1,21.4", null, Gold, 1.4);
                break;
            case "ViewRight":
                IsoBox(12, 13, 7.5, F("#18C9CFD6"), F("#18C9CFD6"), AccentFil, 1.2);
                Ln(20, 21.5, 16.6, 20, Gold, 1.6); P("M17.8,17.9 L16.1,19.8 L17.9,21.4", null, Gold, 1.4);
                break;
            case "ViewIso":
                IsoBox(12, 13.5, 7.5);
                Ln(20.5, 4.5, 17, 8, Gold, 1.6); P("M17.2,5.3 L16.6,8.4 L19.7,7.8", null, Gold, 1.4);
                break;

            // A view being pocketed, and one coming back out.
            case "ViewSave":
                IsoBox(9.5, 11, 5.5);
                P("M15,17.5 L15,10.5", null, Green, 1.8);
                P("M12.6,12.6 L15,10.2 L17.4,12.6", null, Green, 1.6);
                P("M11.5,19 L21.5,19 L21.5,22 L11.5,22 Z", G("#FF3A4150", "#FF262B34"), Edge, 1.2);
                break;

            case "ViewRestore":
                IsoBox(14.5, 11, 5.5);
                P("M9,10.5 L9,17.5", null, Gold, 1.8);
                P("M6.6,15.4 L9,17.8 L11.4,15.4", null, Gold, 1.6);
                P("M2.5,6 L12.5,6 L12.5,9 L2.5,9 Z", G("#FF3A4150", "#FF262B34"), Edge, 1.2);
                break;

            case "ViewManager":
                IsoBox(8, 8.5, 4.6);
                IsoBox(8, 16.5, 4.6);
                Ln(15, 7, 22, 7, Dim, 1.5); Ln(15, 10, 20, 10, Dim, 1.3);
                Ln(15, 15, 22, 15, Dim, 1.5); Ln(15, 18, 20, 18, Dim, 1.3);
                break;

            // One object kept, the rest ghosted away.
            case "IsolateObject":
                AddFace(new[] { new Point(3, 8), new Point(8, 5), new Point(8, 11), new Point(3, 14) }, null, F("#33C9CFD6"), 1.0, true);
                AddFace(new[] { new Point(16, 13), new Point(21, 10), new Point(21, 16), new Point(16, 19) }, null, F("#33C9CFD6"), 1.0, true);
                IsoBox(12, 14, 6, GoldFil, G("#FFD8A030", "#FFB07A18"), G("#FFC08820", "#FF8F6010"), 1.5);
                break;

            case "HideObject":
                IsoBox(10, 13, 5.5, Glass, Glass, Glass, 1.1);
                P("M3.5,6.5 q8,-5.5 16,0 q-8,5.5 -16,0", null, Dim, 1.4);
                Ln(3.5, 3.5, 19.5, 9.5, Red, 1.8);
                break;

            case "Unisolate":
                AddFace(Plate(19), TealFil, Teal, 1.3, false);
                AddFace(Plate(13), TealFil, Teal, 1.3, false);
                AddFace(Plate(7), TealFil, Teal, 1.3, false);
                break;

            // Window panels, the one being toggled picked out.
            case "PanelLeft":
                Rect(2.5, 4, 19, 16, Glass, Edge, 1.2);
                Rect(2.5, 4, 6.5, 16, AccentFil, Accent, 1.3);
                break;
            case "PanelRight":
                Rect(2.5, 4, 19, 16, Glass, Edge, 1.2);
                Rect(15, 4, 6.5, 16, AccentFil, Accent, 1.3);
                break;
            case "PanelBottom":
                Rect(2.5, 4, 19, 16, Glass, Edge, 1.2);
                Rect(2.5, 14, 19, 6, AccentFil, Accent, 1.3);
                break;

            // A drawing being redrawn.
            case "Regen":
                P("M5,17 a7.5,7.5 0 1 1 3,4.2", null, Green, 2.0);
                P("M2.2,13.6 L5.1,16.9 L8.4,14.3", null, Green, 1.7);
                Ln(9, 11, 16, 11, Accent, 1.4);
                Ln(9, 14, 14, 14, Accent, 1.4);
                break;

            // A small keymap inset in the corner of a sheet.
            case "VicinityMap":
                Paper(2.5, 3.5, 19, 17, Glass, 1.2);
                Rect(4.5, 5.5, 7, 5.5, F("#332FB8A0"), Teal, 1.3);
                Ln(5.5, 8, 10.5, 8, Teal, 0.8); Ln(8, 5.5, 8, 11, Teal, 0.8);
                Circ(8, 8.2, 1.1, GoldFil, GoldDeep, 0.9);
                Ln(5, 14, 19, 14, Dim, 1.2);
                Ln(5, 17, 16, 17, Dim, 1.2);
                break;
        }
    }

    /// <summary>
    /// Surface analysis icons. Each is the same triangulated patch with what the tool
    /// does laid over it, so the group reads as one family.
    /// </summary>
    private void DrawSurfaceAnalysis(string variant)
    {
        // The patch every icon is built on: four faces meeting in the middle.
        Point[] T1 = { new(2.5, 14), new(9, 5.5), new(13, 13) };
        Point[] T2 = { new(9, 5.5), new(18, 7), new(13, 13) };
        Point[] T3 = { new(2.5, 14), new(13, 13), new(8.5, 20.5) };
        Point[] T4 = { new(13, 13), new(18, 7), new(21, 17), new(8.5, 20.5) };

        void Patch(Brush a, Brush b, Brush c, Brush d, double th = 0.9)
        {
            AddFace(T1, a, Edge, th, false);
            AddFace(T2, b, Edge, th, false);
            AddFace(T3, c, Edge, th, false);
            AddFace(T4, d, Edge, th, false);
        }

        switch (variant)
        {
            // Height bands: cool low, warm high.
            case "SurfaceBands":
                Patch(F("#883B82F6"), F("#883FC5B7"), F("#884CBF6A"), F("#88E8604E"));
                break;

            // Slope bands: green gentle, red steep.
            case "SurfaceSlopeMap":
                Patch(F("#884CBF6A"), F("#88F5B840"), F("#888FBF63"), F("#88E8604E"));
                break;

            // Back to a bare mesh.
            case "SurfacePlain":
                Patch(Glass, Glass, Glass, Glass, 1.1);
                break;

            // Downhill arrows on each face.
            case "SurfaceArrows":
                Patch(Glass, Glass, Glass, Glass, 0.8);
                Arrow(7.5, 11, 1.1, 0.6);
                Arrow(13.5, 8.5, 0.4, 1.2);
                Arrow(7.8, 16.5, 1.0, -0.5);
                Arrow(15.5, 14.5, 0.9, 0.9);
                break;

            // Water finding its way down.
            case "SurfaceFlow":
                Patch(Glass, Glass, Glass, Glass, 0.8);
                P("M6,6.5 q1.5,4 4.5,4.5 q3.5,0.6 3.8,4 q0.3,3.4 4.7,4.8", null, F("#FF3F9CE8"), 2.2);
                Circ(6, 6.5, 1.7, F("#FF5BD1A0"), null, 0);
                Circ(19, 19.8, 1.7, F("#FFE8604E"), null, 0);
                break;

            case "SurfaceFlowClear":
                Patch(Glass, Glass, Glass, Glass, 0.8);
                P("M6,6.5 q1.5,4 4.5,4.5 q3.5,0.6 3.8,4", null, F("#553F9CE8"), 2.0);
                Ln(14.5, 13, 21.5, 20, Red, 2.2);
                Ln(21.5, 13, 14.5, 20, Red, 2.2);
                break;

            // Two surfaces with the earth between them called out.
            case "SurfaceVolume":
                P("M2.5,9 L9,4.5 L15,8 L21.5,5", null, Dim, 1.6);
                P("M2.5,17.5 L9,13.5 L15,17 L21.5,14", null, Teal, 1.8);
                for (double x = 4.5; x <= 20; x += 3.4)
                {
                    double t = (x - 2.5) / 19;
                    double top = 9 + (x < 9 ? -(x - 2.5) * 0.69 : x < 15 ? (x - 9) * 0.58 - 4.5 : -(x - 15) * 0.46 + 3.5);
                    double bot = top + 8.6;
                    Ln(x, top, x, bot, F("#66F5B840"), 1.4);
                }
                break;
        }

        void Arrow(double x, double y, double dx, double dy)
        {
            double len = Math.Sqrt(dx * dx + dy * dy);
            dx /= len; dy /= len;
            double s = 2.6;
            Ln(x - dx * s, y - dy * s, x + dx * s, y + dy * s, GoldDeep, 1.3);
            var head = new Polygon { Fill = GoldDeep, StrokeThickness = 0 };
            head.Points.Add(new Point(x + dx * s, y + dy * s));
            head.Points.Add(new Point(x + dx * (s - 1.6) - dy * 0.8, y + dy * (s - 1.6) + dx * 0.8));
            head.Points.Add(new Point(x + dx * (s - 1.6) + dy * 0.8, y + dy * (s - 1.6) - dx * 0.8));
            Root.Children.Add(head);
        }
    }

    // ================= survey symbols =================
    // Drawn so each is told apart by its outline. Inside detail is the first thing to go at nine
    // pixels across, and a set of symbols told apart by their insides is a set of circles.

    /// <summary>
    /// The pen a symbol of this size is drawn with.
    ///
    /// Proportional, because that is what went wrong the first time: a fixed 1.2 pen on a ring of
    /// radius 2 leaves a hole 1.6 across, and the cross inside it closes that - so a shot, a
    /// manhole and a hydrant all came out as the same filled disc. Nothing here sets its own
    /// thickness any more.
    /// </summary>
    private static double SymThick(double r) => Math.Max(0.95, r * 0.38);

    /// <summary>A manhole: the frame and its cover.</summary>
    private void TinyManhole(double cx, double cy, double r, Brush ink)
    {
        double th = SymThick(r);
        Circ(cx, cy, r, null, ink, th);
        Circ(cx, cy, r * 0.52, null, ink, th * 0.85);
    }

    /// <summary>A hydrant: the ring, the arms right through it, and the body.</summary>
    private void TinyHydrant(double cx, double cy, double r, Brush ink, Brush fill)
    {
        double th = SymThick(r);
        AddDot(new Point(cx, cy), fill, r * 0.9);
        Circ(cx, cy, r, null, ink, th);
        Ln(cx - r * 1.25, cy, cx + r * 1.25, cy, ink, th);
        Ln(cx, cy - r * 1.25, cx, cy + r * 1.25, ink, th);
    }

    /// <summary>A tree: the canopy over its trunk.</summary>
    private void TinyTree(double cx, double cy, double r, Brush ink, Brush? fill)
    {
        double th = SymThick(r);
        Circ(cx, cy - r * 0.25, r, fill, ink, th);
        Ln(cx, cy + r * 0.62, cx, cy + r * 1.5, ink, th);
    }

    /// <summary>A sign: the board and its post. The one symbol in the set that has a front.</summary>
    private void TinySign(double cx, double cy, double r, Brush ink, Brush? fill)
    {
        double th = SymThick(r);

        AddFace(new[]
        {
            new Point(cx - r * 0.9, cy - r), new Point(cx + r * 0.9, cy - r),
            new Point(cx + r * 0.9, cy + r * 0.1), new Point(cx - r * 0.9, cy + r * 0.1),
        }, fill, ink, th, false);

        Ln(cx, cy + r * 0.1, cx, cy + r * 1.35, ink, th);
    }

    /// <summary>
    /// A shot: a circle with a cross inside it, which is the marker a point is drawn with.
    ///
    /// Inside it and not through it. A cross running past its own circle reads as a plus sign at
    /// this size, and a plus sign is what Add Symbols draws to mean add.
    /// </summary>
    private void TinyShot(double cx, double cy, double r, Brush ink)
    {
        double th = SymThick(r) * 0.85;
        Circ(cx, cy, r, null, ink, th);
        Ln(cx - r * 0.55, cy, cx + r * 0.55, cy, ink, th);
        Ln(cx, cy - r * 0.55, cx, cy + r * 0.55, ink, th);
    }

    /// <summary>The ground, with its hatching.</summary>
    private void Ground(double y)
    {
        Ln(2.2, y, 21.8, y, Edge, 1.4);
        for (double x = 3.6; x < 21.4; x += 3.2) Ln(x, y, x - 1.5, y + 2.1, EdgeDeep, 0.9);
    }

    /// <summary>
    /// The catalogue: the folders down one side and the symbols filed in them down the other.
    ///
    /// Two columns because that is what the thing is. A library is only a library once it is
    /// filed, and a grid of symbols with no tree beside it is the drawer somebody tipped out.
    /// </summary>
    private void DrawSymbolLibrary()
    {
        Rect(1.8, 3, 20.4, 18, Glass, EdgeDeep, 1.2);
        Ln(7.8, 3, 7.8, 21, EdgeDeep, 1);

        for (int i = 0; i < 3; i++)
        {
            double y = 7.2 + i * 4.8;
            AddDot(new Point(3.7, y), i == 0 ? GoldFil : AccentFil, 2.4);
            Ln(5.1, y, 6.7, y, i == 0 ? Gold : Dim, 1.2);
        }

        TinyHydrant(12.1, 8, 2.6, Red, RedFil);
        TinyTree(18.1, 7.8, 2.6, Green, GreenFil);
        TinyManhole(12.1, 16.2, 2.6, Violet);
        TinySign(18.1, 15.8, 2.6, Teal, TealFil);
    }

    /// <summary>
    /// Add Symbols: a symbol coming down onto shots that are already there.
    ///
    /// The arrow is the icon. The command does not make symbols and does not make points — it
    /// joins the two — so a picture of a symbol on its own would be the catalogue again.
    /// </summary>
    private void DrawAddSymbols()
    {
        TinyShot(4.6, 18.6, 2.8, Accent);
        TinyShot(11.6, 18.6, 2.8, Accent);
        TinyShot(18.6, 18.6, 2.8, Accent);

        TinyHydrant(11.6, 5.4, 3.1, Red, RedFil);
        Ln(11.6, 9.6, 11.6, 13, Gold, 1.7);
        P("M9.9,11.5 L11.6,13.8 L13.3,11.5", null, Gold, 1.6);

        Ln(20.4, 3, 20.4, 7.6, Green, 1.9);
        Ln(18.1, 5.3, 22.7, 5.3, Green, 1.9);
    }

    /// <summary>The list: the symbols placed, each a different shape, the first picked out.</summary>
    private void DrawSymbolList()
    {
        Rect(2.4, 3.4, 19.2, 17.2, Glass, EdgeDeep, 1.2);

        TinyHydrant(6.6, 7.4, 2.3, Red, RedFil);
        Ln(10.6, 7.4, 19.2, 7.4, Gold, 1.5);

        TinyTree(6.6, 12.2, 2.3, Dim, null);
        Ln(10.6, 12.2, 16.4, 12.2, Dim, 1.3);

        TinySign(6.6, 16.8, 2.3, Dim, null);
        Ln(10.6, 16.8, 17.8, 16.8, Dim, 1.3);
    }

    /// <summary>
    /// Sliding it: the shot stays where the crew put it and the symbol's base goes somewhere else.
    ///
    /// The spec's own worked example, drawn. A pole shot at its top at 118.20 with its base
    /// brought down to the ground at 109.50 is one object with two elevations nine feet apart, and
    /// neither of them is wrong — so the icon has to show two marks and the throw between them. An
    /// icon showing one would be saying the thing this command exists to deny.
    /// </summary>
    private void DrawSymbolSlide()
    {
        Ground(19.6);

        // The shot, at the top of the pole, which nothing here moves.
        TinyShot(8.8, 4.6, 2.9, Gold);

        // The pole, and its base brought down onto the ground.
        Ln(8.8, 7.5, 8.8, 19.6, AccentDeep, 2);
        Ln(6.4, 19.6, 11.2, 19.6, AccentDeep, 1.7);

        // Where the base was before, dashed, and the throw down to where it is now.
        AddFace(new[] { new Point(6.4, 12.6), new Point(11.2, 12.6) }, null, Dim, 1.3, true);
        Ln(16.4, 12.4, 16.4, 18.6, Gold, 1.6);
        P("M14.8,16.8 L16.4,19.2 L18,16.8", null, Gold, 1.5);
    }

    /// <summary>
    /// Snapping it: the base read off the ground rather than off a number.
    ///
    /// The square is the snap mark this program draws everywhere else, so the icon says which of
    /// the two commands it is without anybody reading the label.
    /// </summary>
    private void DrawSymbolSnap()
    {
        Ground(17.2);

        TinyShot(12, 4.4, 2.9, Gold);
        Ln(12, 7.3, 12, 17.2, AccentDeep, 2);

        Rect(9.4, 14.6, 5.2, 5.2, null, Green, 1.7);
        AddDot(new Point(12, 17.2), GreenFil, 3.2);
    }

    /// <summary>
    /// Turning it: a symbol that has a front, and the swing round it.
    ///
    /// A sign, because rotation only means anything to a symbol you can tell the front of. A
    /// manhole turned forty-five degrees is a manhole.
    /// </summary>
    private void DrawSymbolTurn()
    {
        TinySign(12, 14.8, 4.2, Accent, AccentFil);

        P("M4.4,10.4 A8.6,8.6 0 0 1 19.6,10.4", null, Gold, 1.8);
        P("M17.2,9.2 L20.2,10.8 L18.6,13.4", null, Gold, 1.6);
    }

    /// <summary>
    /// Sizing it: the symbol as it is, and the size it is being given.
    ///
    /// Two of the same symbol with a measure under them, rather than an arrow on one: the command
    /// takes two numbers — what the plan symbol plots at and what the model is in feet — and the
    /// picture should not suggest there is one.
    /// </summary>
    private void DrawSymbolSize()
    {
        TinyTree(6.2, 11.4, 2.3, Accent, AccentFil);
        TinyTree(15.6, 9.6, 4.4, Green, GreenFil);

        Ln(3.4, 19.4, 20.6, 19.4, Gold, 1.4);
        P("M5.2,17.9 L3.2,19.4 L5.2,20.9", null, Gold, 1.3);
        P("M18.8,17.9 L20.8,19.4 L18.8,20.9", null, Gold, 1.3);
    }

    /// <summary>
    /// Which halves show: the plan symbol and the model, each able to be off on its own.
    ///
    /// A sheet beside a cube, because that is the actual distinction — one of them is what plots
    /// and the other is what the model shows, and they are two drawings of one thing.
    /// </summary>
    private void DrawSymbolShow()
    {
        Paper(1.4, 5, 9.4, 14, Glass, 1.2);
        TinyHydrant(6.1, 12, 2.6, Accent, AccentFil);

        AddFace(new[] { new Point(16.6, 5.4), new Point(21.6, 8.4), new Point(16.6, 11.4), new Point(11.6, 8.4) },
                IsoTop, AccentDeep, 1.1, false);
        AddFace(new[] { new Point(11.6, 8.4), new Point(16.6, 11.4), new Point(16.6, 17.6), new Point(11.6, 14.6) },
                IsoLeft, AccentDeep, 1.1, false);
        AddFace(new[] { new Point(16.6, 11.4), new Point(21.6, 8.4), new Point(21.6, 14.6), new Point(16.6, 17.6) },
                IsoRight, AccentDeep, 1.1, false);
    }


    // ================= the general drafting edits =================
    // One motif each, and the motif is always the *change*: what the object was, what it became,
    // and the one mark that says which operation did it. An icon of a plain rectangle would be
    // seventeen icons of a plain rectangle.

    /// <summary>An arrowhead at the end of a run, pointing the way the run travels.</summary>
    private void Barb(double x1, double y1, double x2, double y2, Brush ink, double size)
    {
        var d = new Vector(x2 - x1, y2 - y1);
        if (d.LengthSquared < 1e-9) return;
        d.Normalize();

        var n = new Vector(-d.Y, d.X);
        var tip = new Point(x2, y2);
        var back = tip - d * size;

        AddFace(new[] { tip, back + n * size * 0.5, back - n * size * 0.5 }, ink, ink, 0.6, false);
    }

    /// <summary>A straight run with a head on it.</summary>
    private void Shaft(double x1, double y1, double x2, double y2, Brush ink, double th)
    {
        Ln(x1, y1, x2, y2, ink, th);
        Barb(x1, y1, x2, y2, ink, 3.4);
    }

    /// <summary>A curved run with a head on it, for the turning operations.</summary>
    private void Sweep(double cx, double cy, double r, double from, double to, Brush ink, double th)
    {
        const int steps = 18;
        double a0 = from * Math.PI / 180, a1 = to * Math.PI / 180;

        double px = cx + r * Math.Cos(a0), py = cy + r * Math.Sin(a0);

        for (int i = 1; i <= steps; i++)
        {
            double a = a0 + (a1 - a0) * i / steps;
            double x = cx + r * Math.Cos(a), y = cy + r * Math.Sin(a);
            Ln(px, py, x, y, ink, th);
            if (i == steps) Barb(px, py, x, y, ink, 3.6);
            px = x; py = y;
        }
    }

    /// <summary>A small square, the stand-in for "an object" in all of these.</summary>
    private void Box(double x, double y, double w, double h, Brush? fill, Brush ink, bool dashed)
    {
        AddFace(new[] { new Point(x, y), new Point(x + w, y),
                        new Point(x + w, y + h), new Point(x, y + h) },
                fill, ink, 1.5, dashed);
    }

    /// <summary>MOVE: where it was, where it went, and the shift between them.</summary>
    private void DrawModifyMove()
    {
        Box(2.6, 12.4, 7.4, 7.4, null, Dim, true);
        Box(13.4, 4.4, 7.4, 7.4, AccentFil, Accent, false);
        Shaft(7.4, 13.6, 14.6, 10.2, Gold, 1.8);
    }

    /// <summary>COPY: the original stays, which is the whole difference from MOVE.</summary>
    private void DrawModifyCopy()
    {
        Box(3.2, 11.0, 8.2, 8.2, Glass, EdgeDeep, false);
        Box(9.4, 4.2, 8.2, 8.2, AccentFil, Accent, false);
        Shaft(8.4, 12.2, 12.4, 9.4, Gold, 1.6);
    }

    /// <summary>ROTATE: the object turned about a base point, and the sweep that turned it.</summary>
    private void DrawModifyRotate()
    {
        AddDot(new Point(12, 17.4), Gold, 3.4);
        Box(13.0, 8.0, 7.2, 7.2, AccentFil, Accent, false);
        Box(4.0, 12.0, 7.2, 7.2, null, Dim, true);
        Sweep(12, 17.4, 9.2, 196, 258, Gold, 1.7);
    }

    /// <summary>SCALE: the same object at two sizes about one corner.</summary>
    private void DrawModifyScale()
    {
        Box(3.4, 10.8, 8.0, 8.0, AccentFil, Accent, false);
        Box(3.4, 3.6, 15.2, 15.2, null, Dim, true);
        AddDot(new Point(3.4, 18.8), Gold, 3.2);
        Shaft(11.8, 10.4, 17.6, 4.8, Gold, 1.7);
    }

    /// <summary>MIRROR: a shape and its reflection, and the line they are reflected in.</summary>
    private void DrawModifyMirror()
    {
        AddFace(new[] { new Point(3.0, 4.6), new Point(9.4, 11.2), new Point(3.0, 17.8) },
                AccentFil, Accent, 1.5, false);

        AddFace(new[] { new Point(21.0, 4.6), new Point(14.6, 11.2), new Point(21.0, 17.8) },
                Glass, EdgeDeep, 1.5, false);

        Ln(12, 2.4, 12, 20.4, Gold, 1.6);
        Ln(12, 2.4, 12, 20.4, Gold, 1.6);
    }

    /// <summary>ARRAY: rows and columns of it.</summary>
    private void DrawModifyArray()
    {
        for (int r = 0; r < 3; r++)
            for (int c = 0; c < 3; c++)
            {
                bool first = r == 0 && c == 0;
                Box(3.0 + c * 6.6, 3.0 + r * 6.6, 4.8, 4.8,
                    first ? AccentFil : Glass, first ? Accent : EdgeDeep, false);
            }
    }

    /// <summary>ALIGN: two points on the object brought onto two points somewhere else.</summary>
    private void DrawModifyAlign()
    {
        Ln(2.8, 17.6, 11.2, 14.0, Dim, 1.6);
        AddDot(new Point(2.8, 17.6), Dim, 3.2);
        AddDot(new Point(11.2, 14.0), Dim, 3.2);

        Ln(12.6, 9.6, 21.2, 4.0, Accent, 2.0);
        AddDot(new Point(12.6, 9.6), Gold, 3.4);
        AddDot(new Point(21.2, 4.0), Gold, 3.4);

        Ln(5.2, 15.4, 13.8, 9.0, Gold, 1.0);
    }

    /// <summary>STRETCH: one end held, the other pulled, and the window that said which.</summary>
    private void DrawModifyStretch()
    {
        Box(2.6, 8.0, 12.0, 8.0, AccentFil, Accent, false);
        Box(11.0, 5.0, 10.4, 14.0, null, Gold, true);
        Shaft(15.4, 12.0, 21.4, 12.0, Gold, 1.8);
        Ln(2.6, 6.4, 2.6, 17.6, Dim, 1.4);
    }

    /// <summary>EXPLODE: the four sides of it, come apart.</summary>
    private void DrawModifyExplode()
    {
        Ln(5.0, 3.2, 15.4, 3.2, Accent, 2.0);
        Ln(18.4, 6.2, 18.4, 16.6, Accent, 2.0);
        Ln(16.0, 19.8, 5.6, 19.8, Accent, 2.0);
        Ln(2.8, 16.2, 2.8, 5.8, Accent, 2.0);

        AddDot(new Point(12, 11.6), Gold, 3.0);
    }

    /// <summary>OFFSET: the same run again, a distance to the side.</summary>
    private void DrawModifyOffset()
    {
        Ln(2.6, 16.6, 8.6, 9.6, Accent, 2.0);
        Ln(8.6, 9.6, 14.2, 13.4, Accent, 2.0);
        Ln(14.2, 13.4, 21.4, 6.2, Accent, 2.0);

        Ln(2.6, 21.0, 8.3, 14.4, EdgeDeep, 1.5);
        Ln(8.3, 14.4, 14.4, 18.4, EdgeDeep, 1.5);
        Ln(14.4, 18.4, 21.4, 11.0, EdgeDeep, 1.5);

        Ln(5.4, 12.9, 5.4, 17.8, Gold, 1.2);
    }

    /// <summary>TRIM: the cutting edge, and the stub past it that goes.</summary>
    private void DrawModifyTrim()
    {
        Ln(12.4, 2.6, 12.4, 21.0, Gold, 1.8);
        Ln(2.6, 11.8, 12.4, 11.8, Accent, 2.2);
        Ln(12.4, 11.8, 21.4, 11.8, Red, 1.4);

        Ln(15.0, 8.4, 19.4, 15.2, Red, 1.6);
        Ln(19.4, 8.4, 15.0, 15.2, Red, 1.6);
    }

    /// <summary>EXTEND: the boundary, and the end carried on to reach it.</summary>
    private void DrawModifyExtend()
    {
        Ln(19.6, 2.6, 19.6, 21.0, Gold, 1.8);
        Ln(2.6, 11.8, 11.4, 11.8, Accent, 2.2);
        Shaft(11.4, 11.8, 19.0, 11.8, Green, 1.6);
    }

    /// <summary>BREAK: one run with a piece taken out of the middle.</summary>
    private void DrawModifyBreak()
    {
        Ln(2.6, 11.8, 9.0, 11.8, Accent, 2.2);
        Ln(15.0, 11.8, 21.4, 11.8, Accent, 2.2);

        Ln(9.0, 7.0, 9.0, 16.6, Gold, 1.4);
        Ln(15.0, 7.0, 15.0, 16.6, Gold, 1.4);
    }

    /// <summary>JOIN: two runs and the one corner they become.</summary>
    private void DrawModifyJoin()
    {
        Ln(2.6, 18.0, 11.4, 18.0, Accent, 2.2);
        Ln(12.6, 6.0, 21.4, 6.0, EdgeDeep, 2.0);

        Shaft(11.4, 16.4, 11.4, 8.0, Gold, 1.5);
        AddDot(new Point(12.0, 12.0), Green, 4.0);
    }

    /// <summary>LENGTHEN: the end moved along its own direction by a stated amount.</summary>
    private void DrawModifyLengthen()
    {
        Ln(2.6, 14.6, 13.0, 14.6, Accent, 2.4);
        Shaft(13.0, 14.6, 21.4, 14.6, Green, 1.7);

        Ln(13.0, 6.0, 13.0, 12.4, Dim, 1.2);
        Ln(21.4, 6.0, 21.4, 12.4, Dim, 1.2);
        Ln(13.0, 9.2, 21.4, 9.2, Gold, 1.3);
    }

    /// <summary>FILLET: the corner, rounded.</summary>
    private void DrawModifyFillet()
    {
        Ln(2.6, 20.4, 14.0, 20.4, Accent, 2.2);
        Ln(20.4, 2.6, 20.4, 14.0, Accent, 2.2);

        Sweep(14.0, 14.0, 6.4, 90, 0, Gold, 2.2);

        Box(16.4, 16.4, 4.4, 4.4, null, Dim, true);
    }

    /// <summary>CHAMFER: the same corner, cut off straight.</summary>
    private void DrawModifyChamfer()
    {
        Ln(2.6, 20.4, 13.2, 20.4, Accent, 2.2);
        Ln(20.4, 2.6, 20.4, 13.2, Accent, 2.2);

        Ln(13.2, 20.4, 20.4, 13.2, Gold, 2.2);

        Box(16.4, 16.4, 4.4, 4.4, null, Dim, true);
    }

    /// <summary>
    /// The drawing cap: a planting of trees with a line across it, the ones above it drawn and
    /// the ones below it left out.
    ///
    /// Trees because that is the case — the spec asks for instance rendering because of
    /// vegetation — and the line because the whole point of the command is that there is a line
    /// and the program will now tell you how many are under it. The dim row is the icon: a cap
    /// nobody could see was the fault this command exists to fix.
    /// </summary>
    private void DrawSymbolCap()
    {
        foreach (double x in new[] { 5.6, 12.0, 18.4 })
            TinyTree(x, 6.0, 2.2, Accent, AccentFil);

        Ln(2.2, 12.4, 21.8, 12.4, Red, 1.8);

        foreach (double x in new[] { 5.6, 12.0, 18.4 })
            TinyTree(x, 18.0, 2.2, Dim, null);
    }

    /// <summary>
    /// Taking it off: the symbol struck out, and the shot under it left standing.
    ///
    /// The shot is the point of the icon. Removing a symbol does not remove a point, and this is
    /// the command somebody reaches for when they meant to delete the shot.
    /// </summary>
    private void DrawSymbolErase()
    {
        TinyShot(8.6, 17.4, 2.9, Accent);
        TinySign(8.6, 8.6, 3.6, Dim, null);

        Ln(15, 3.6, 21.8, 10.4, Red, 2.2);
        Ln(21.8, 3.6, 15, 10.4, Red, 2.2);
    }

    // ================= the cut/fill boundary =================
    /// <summary>
    /// The boundary itself: a heavy line bending across the icon with a bubble on it, cut above
    /// and fill below.
    ///
    /// The bend is the whole motif. A straight line with letters either side is a section mark,
    /// which this program already has an icon for; a line that wanders is a contour, and that is
    /// what this is — the contour of the difference between two surfaces, at nought.
    /// </summary>
    private void DrawCutFillBoundary()
    {
        CutFillLine(AccentDeep, 2.4);

        CutFillBubble(11.4, 11.4, Accent, Glass);

        // Either side of the bend, in the open ground the line leaves. On a plan the letters sit
        // where there is room for them, and an icon where they overlap the line is an icon of two
        // coloured smudges.
        Txt("C", 16.6, 3.2, Red, 8.2);
        Txt("F", 3.4, 14.2, Green, 8.2);
    }

    /// <summary>
    /// The drafting standard: the bubble on its own, measured.
    ///
    /// Sized rather than shown — the arrows are what tells this from the boundary icon at nine
    /// pixels across, where the bubble in both of them is the same handful of dots.
    /// </summary>
    private void DrawCutFillStyle()
    {
        // A straight run rather than the family\u2019s bend: this icon is about the repeat, and a
        // repeat is only visible along something straight.
        Ln(2.2, 9.4, 21.8, 9.4, Dim, 1.6);

        CutFillBubble(6.6, 9.4, AccentDeep, Glass, 3.4, 2.2);
        CutFillBubble(17.4, 9.4, AccentDeep, Glass, 3.4, 2.2);

        // The distance between them, dimensioned, which is what a drafting standard mostly is.
        Ln(6.6, 16.4, 17.4, 16.4, Gold, 1.6);
        P("M6.6,16.4 L8.8,14.8 M6.6,16.4 L8.8,18 M17.4,16.4 L15.2,14.8 M17.4,16.4 L15.2,18",
          null, Gold, 1.4);

        Ln(6.6, 12.2, 6.6, 17.8, EdgeDeep, 1);
        Ln(17.4, 12.2, 17.4, 17.8, EdgeDeep, 1);
    }

    /// <summary>Every boundary on the drawing, listed, with what is wrong with each.</summary>
    private void DrawCutFillList()
    {
        Rect(2.4, 3.4, 19.2, 17.2, Glass, EdgeDeep, 1.2);

        CutFillBubble(6.4, 7.6, Red, RedFil, 2.6, 1.6);
        Ln(10.4, 7.6, 19.2, 7.6, Gold, 1.5);

        CutFillBubble(6.4, 12.2, Dim, null, 2.6, 1.6);
        Ln(10.4, 12.2, 16.4, 12.2, Dim, 1.3);

        CutFillBubble(6.4, 16.8, Dim, null, 2.6, 1.6);
        Ln(10.4, 16.8, 17.8, 16.8, Dim, 1.3);
    }

    /// <summary>
    /// Which halves are drawn: the line kept and the bubbles taken off.
    ///
    /// Two lines side by side, one annotated and one bare, because the choice is between them.
    /// </summary>
    private void DrawCutFillShow()
    {
        // Annotated, on the left.
        P("M3.2,4.4 C5.4,7.4 3.4,10.6 5.6,13.4 C7.4,15.8 6.2,18 7.4,20.2",
          null, AccentDeep, 2.1);
        CutFillBubble(5.3, 12, Accent, Glass, 3.0, 2.0);

        // Bare, on the right.
        P("M15.2,4.4 C17.4,7.4 15.4,10.6 17.6,13.4 C19.4,15.8 18.2,18 19.4,20.2",
          null, Dim, 2.1);
    }

    /// <summary>Nudging one bubble clear of something it is sitting on.</summary>
    private void DrawCutFillMove()
    {
        CutFillLine(Dim, 1.6);

        // Where it was, and where it has gone.
        CutFillBubble(9.2, 14.4, Dim, null, 3.2, 2.1);
        CutFillBubble(15.2, 7.4, Accent, Glass, 3.2, 2.1);

        P("M11.2,12.8 L13.6,9.4", null, Gold, 1.5);
        P("M12.2,9.6 L13.9,9.1 L13.6,10.9", null, Gold, 1.4);
    }

    /// <summary>
    /// Taking the boundary off, which takes nothing off the ground.
    ///
    /// The surfaces are left showing under the strike, the same way the symbol eraser leaves the
    /// shot standing: this is the command somebody reaches for when they meant to delete a design.
    /// </summary>
    private void DrawCutFillErase()
    {
        Ground(19.6);
        CutFillLine(Dim, 1.8);

        Ln(14.2, 3.4, 21.4, 10.6, Red, 2.2);
        Ln(21.4, 3.4, 14.2, 10.6, Red, 2.2);
    }

    /// <summary>The wandering line the family is built on, so all six bend the same way.</summary>
    private void CutFillLine(Brush stroke, double th) =>
        P("M2.6,6.2 C6.4,6.6 7.2,11 11,11.6 C15.2,12.3 16.4,17.4 21.4,17.8",
          null, stroke, th);

    /// <summary>
    /// A bubble: the stadium the boundary is marked with, drawn as the program draws it.
    ///
    /// The same shape the renderer makes — a straight side each way capped by half-circles — so
    /// the icon is a picture of the thing rather than an impression of it.
    /// </summary>
    private void CutFillBubble(double cx, double cy, Brush stroke, Brush? fill,
                               double a = 3.8, double b = 2.4)
    {
        double straight = Math.Max(a - b, 0);

        var pts = new List<Point>();

        for (int i = 0; i <= 12; i++)
        {
            double t = -Math.PI / 2 + i * Math.PI / 12;
            pts.Add(new Point(cx + straight + b * Math.Cos(t), cy + b * Math.Sin(t)));
        }

        for (int i = 0; i <= 12; i++)
        {
            double t = Math.PI / 2 + i * Math.PI / 12;
            pts.Add(new Point(cx - straight + b * Math.Cos(t), cy + b * Math.Sin(t)));
        }

        AddFace(pts.ToArray(), fill, stroke, SymThick(b), false);
    }

    /// <summary>A plain rectangle, for the panel icons.</summary>
    private void Rect(double x, double y, double w, double h, Brush? fill, Brush stroke, double th)
    {
        var r = new Rectangle { Width = w, Height = h, Stroke = stroke, StrokeThickness = th };
        if (fill != null) r.Fill = fill;
        Canvas.SetLeft(r, x); Canvas.SetTop(r, y);
        Root.Children.Add(r);
    }

    private void DrawSheetTool(string variant)
    {
        void Sheet(double x = 3, double y = 3.5, double w = 15, double h = 17)
        {
            Paper(x, y, w, h, Glass, 1.2);
            var tb = new Rectangle { Width = 3.2, Height = h - 2.6, Stroke = Edge, StrokeThickness = 0.9, Fill = AccentFil };
            Canvas.SetLeft(tb, x + w - 4.4); Canvas.SetTop(tb, y + 1.3);
            Root.Children.Add(tb);
        }

        void Viewport()
        {
            Paper(2.5, 4, 19, 16, Glass, 1.1);
            var vp = new Rectangle { Width = 12.5, Height = 9.5, Stroke = Accent, StrokeThickness = 1.7, Fill = AccentFil };
            Canvas.SetLeft(vp, 4.5); Canvas.SetTop(vp, 7);
            Root.Children.Add(vp);
        }

        switch (variant)
        {
            // Paper with a measured width across it.
            case "SheetSize":
                Sheet();
                Ln(3.5, 22, 17.5, 22, Gold, 1.5);
                P("M5.2,20.7 L3.4,22 L5.2,23.3", null, Gold, 1.3);
                P("M15.8,20.7 L17.6,22 L15.8,23.3", null, Gold, 1.3);
                break;

            // Paper with a pencil on it.
            case "SheetRename":
                Sheet();
                P("M11,17.5 L18.5,10 L21,12.5 L13.5,20 L10.4,20.6 Z", GoldFil, GoldDeep, 1.3);
                Ln(18.5, 10, 21, 12.5, GoldDeep, 1.2);
                break;

            case "SheetDelete":
                Sheet();
                Ln(14.5, 4.5, 21.5, 11.5, Red, 2.2);
                Ln(21.5, 4.5, 14.5, 11.5, Red, 2.2);
                break;

            // Viewport with a ratio beside it.
            case "VpScale":
                Viewport();
                Txt("1:", 16.5, 13.5, Gold, 8);
                Ln(4.5, 19.5, 17, 19.5, Gold, 1.3);
                break;

            // Viewport with a four-way move.
            case "VpPan":
                Viewport();
                Ln(10.8, 8.5, 10.8, 15.5, Gold, 1.5);
                Ln(7.3, 12, 14.3, 12, Gold, 1.5);
                P("M9.4,10.1 L10.8,8.4 L12.2,10.1", null, Gold, 1.3);
                P("M9.4,13.9 L10.8,15.6 L12.2,13.9", null, Gold, 1.3);
                P("M9.2,10.6 L7.2,12 L9.2,13.4", null, Gold, 1.3);
                P("M12.4,10.6 L14.4,12 L12.4,13.4", null, Gold, 1.3);
                break;

            case "VpDelete":
                Viewport();
                Ln(15, 5, 21.5, 11.5, Red, 2.2);
                Ln(21.5, 5, 15, 11.5, Red, 2.2);
                break;

            // The title block strip, with its rows called out.
            case "SheetFields":
                Sheet(2.5, 3.5, 11, 17);
                var block = new Rectangle { Width = 8, Height = 16, Stroke = Edge, StrokeThickness = 1.3, Fill = Glass };
                Canvas.SetLeft(block, 14.5); Canvas.SetTop(block, 4);
                Root.Children.Add(block);
                for (int i = 1; i <= 4; i++) Ln(14.5, 4 + i * 3.2, 22.5, 4 + i * 3.2, Edge, 0.9);
                Ln(15.6, 6, 20, 6, Gold, 1.4);
                Ln(15.6, 9.2, 21.4, 9.2, Gold, 1.4);
                Ln(15.6, 12.4, 19, 12.4, Gold, 1.4);
                break;

            // A survey north arrow: solid east half, hollow west half.
            case "NorthArrow":
                Circ(12, 13, 8.2, Glass, Edge, 1.2);
                AddFace(new[] { new Point(12, 5.5), new Point(14.4, 19.5), new Point(12, 16.5) }, GoldFil, GoldDeep, 1.1, false);
                AddFace(new[] { new Point(12, 5.5), new Point(9.6, 19.5), new Point(12, 16.5) }, Glass, GoldDeep, 1.1, false);
                Txt("N", 10.4, 0.5, Gold, 8.5);
                break;

            // A graphic scale, alternating cells with ticks above.
            case "ScaleBar":
                for (int i = 0; i < 4; i++)
                {
                    var cell = new Rectangle
                    {
                        Width = 4.4, Height = 4.2,
                        Stroke = Edge, StrokeThickness = 1,
                        Fill = i % 2 == 0 ? (Brush)TealFil : Glass,
                    };
                    Canvas.SetLeft(cell, 3 + i * 4.4); Canvas.SetTop(cell, 11.5);
                    Root.Children.Add(cell);
                }
                for (int i = 0; i <= 4; i++) Ln(3 + i * 4.4, 9, 3 + i * 4.4, 11.5, Dim, 1.0);
                Ln(3, 18.4, 20.6, 18.4, Teal, 1.4);
                break;

            // Paper going into a plotter.
            case "PlotSheet":
                Sheet(5, 2.5, 14, 11);
                P("M2.5,15 L21.5,15 L21.5,20.5 L2.5,20.5 Z", G("#FF3A4150", "#FF262B34"), Edge, 1.3);
                Ln(5.5, 18, 18.5, 18, Accent, 1.4);
                Ln(12, 13.6, 12, 16.4, Green, 1.6);
                P("M10.2,14.9 L12,16.7 L13.8,14.9", null, Green, 1.4);
                break;

            // Several sheets stacked, going the same way.
            case "BatchPlot":
                Paper(2, 2.5, 12, 10, Glass, 1.0);
                Paper(5, 4.5, 12, 10, Glass, 1.1);
                Sheet(8, 6.5, 13, 10);
                P("M2.5,20.8 L21.5,20.8", null, Edge, 1.4);
                Ln(12, 16.8, 12, 19.6, Green, 1.6);
                P("M10.2,18.1 L12,19.9 L13.8,18.1", null, Green, 1.4);
                break;
        }
    }

    private void DrawViewportIcon(bool fit)
    {
        Paper(3, 4, 18, 16, Glass, 1.2);
        var vp = new Rectangle { Width = 12, Height = 9, Stroke = Accent, StrokeThickness = 1.7, Fill = AccentFil };
        Canvas.SetLeft(vp, 5.5); Canvas.SetTop(vp, 7);
        Root.Children.Add(vp);
        if (fit)
        {
            // outward arrows: the viewport fills the sheet
            Ln(8, 11.5, 6.6, 10.1, Gold, 1.3); P("M6.4,11.6 L6.4,9.9 L8.1,9.9", null, Gold, 1.2);
            Ln(15, 15, 16.4, 16.4, Gold, 1.3); P("M16.6,14.9 L16.6,16.6 L14.9,16.6", null, Gold, 1.2);
        }
        else
        {
            Ln(9, 11.5, 14, 11.5, Edge, 1.1);
            Ln(9, 14, 12, 14, Edge, 1.1);
        }
    }

    private void DrawTitleBlock()
    {
        Paper(3.5, 4, 17, 16);
        var tb = new Rectangle { Width = 6, Height = 13, Stroke = Accent, StrokeThickness = 1.5, Fill = AccentFil };
        Canvas.SetLeft(tb, 13); Canvas.SetTop(tb, 5.5);
        Root.Children.Add(tb);
        Ln(13, 11, 19, 11, Accent, 1.1);
        Ln(13, 14.5, 19, 14.5, Accent, 1.1);
    }

    private void DrawSheetSet()
    {
        Paper(3, 6, 13, 15, PlateDk, 1.2);
        Paper(5.5, 4.5, 13, 15, PlateMd, 1.2);
        Paper(8, 3, 13, 15, Glass, 1.4);
        Ln(10, 7, 18, 7, Accent, 1.2);
        Ln(10, 10, 18, 10, Accent, 1.2);
        Ln(10, 13, 15, 13, Accent, 1.2);
    }

    private void DrawPageSetup()
    {
        Paper(3.5, 4, 14, 16);
        DrawSettingsGear(17.5, 16.5, 5.2);
    }

    private void DrawSettingsGear(double cx, double cy, double r)
    {
        var gear = new Polygon { Fill = Glass, Stroke = Accent, StrokeThickness = 1.1, StrokeLineJoin = PenLineJoin.Round };
        for (int i = 0; i < 16; i++)
        {
            double rr = (i % 2 == 0) ? r : r * 0.7;
            double a = i * Math.PI / 8;
            gear.Points.Add(new Point(cx + rr * Math.Cos(a), cy + rr * Math.Sin(a)));
        }
        Root.Children.Add(gear);
        Circ(cx, cy, r * 0.32, null, Accent, 1.1);
    }

    // ===================== work planes =====================
    private static readonly Brush PlaneFill = G("#7FBEFF66", "#2E6FD966");

    /// <summary>A highlighted construction plane inside a reference cube.</summary>
    private void DrawWorkPlane(string kind)
    {
        // faint reference cube for orientation
        AddFace(TopFace, null, F("#44C9CFD6"), 1.0, false);
        AddFace(LeftFace, null, F("#44C9CFD6"), 1.0, false);
        AddFace(RightFace, null, F("#44C9CFD6"), 1.0, false);

        switch (kind)
        {
            case "xy": AddFace(TopFace, PlaneFill, Accent, 1.8, false); break;
            case "xz": AddFace(LeftFace, PlaneFill, Accent, 1.8, false); break;
            case "yz": AddFace(RightFace, PlaneFill, Accent, 1.8, false); break;

            case "face":
                AddFace(RightFace, PlaneFill, Gold, 1.8, false);
                AddDot(new Point(16.2, 12.5), Gold, 3.4);
                break;

            case "3pt":
                AddFace(TopFace, PlaneFill, Accent, 1.6, false);
                foreach (var p in new[] { V5, V0, Cc }) AddDot(p, Gold, 3.6);
                break;

            case "offset":
                AddFace(TopFace, null, F("#66C9CFD6"), 1.2, true);
                AddFace(new[] { new Point(3.5, 12.5), new Point(12, 7.5), new Point(20.5, 12.5), new Point(12, 16.5) },
                        PlaneFill, Accent, 1.7, false);
                Ln(21.5, 8, 21.5, 12.5, Gold, 1.4);
                P("M20.3,10.6 L21.5,12.8 L22.7,10.6", null, Gold, 1.3);
                break;

            case "align":
                AddFace(new[] { new Point(3.5, 15), new Point(11, 6.5), new Point(20.5, 9.5), new Point(13, 18) },
                        PlaneFill, Accent, 1.7, false);
                Ln(11.8, 12.2, 16.5, 5.5, Gold, 1.6);          // normal
                P("M15,6.2 L16.8,5 L17.6,7", null, Gold, 1.4);
                break;

            case "reset":
                AddFace(TopFace, PlaneFill, Accent, 1.7, false);
                P("M8.5,19.5 a4.6,4.6 0 1 0 1.6,-4", null, Green, 1.7);
                P("M8.4,12.1 L10.4,15.2 L7.3,16.4", null, Green, 1.5);
                break;

            // A plane dropped on one side, with the fall line running down it.
            case "tilt":
                AddFace(TopFace, null, F("#44C9CFD6"), 1.1, true);
                AddFace(new[] { new Point(3.5, 10), new Point(12, 5), new Point(20.5, 15), new Point(12, 20) },
                        PlaneFill, Accent, 1.8, false);
                Ln(9.5, 8.8, 16.2, 16.9, Gold, 1.7);
                P("M13.5,16.9 L16.6,17.6 L15.9,14.4", GoldFil, Gold, 1.3);
                break;

            // The same plane laid back down flat.
            case "level":
                AddFace(new[] { new Point(3.5, 10), new Point(12, 5), new Point(20.5, 15), new Point(12, 20) },
                        null, F("#55C9CFD6"), 1.1, true);
                AddFace(TopFace, PlaneFill, Green, 1.8, false);
                Ln(16.8, 6.5, 16.8, 10.2, Green, 1.6);
                P("M15,8.6 L16.8,10.8 L18.6,8.6", null, Green, 1.4);
                break;
        }
    }

    // ===================== viewport layouts =====================
    /// <summary>Panes of the viewport: 1 = single, 2 = side by side, 3 = stacked, 4 = quad.</summary>
    private void DrawLayout(int mode)
    {
        void Pane(double x, double y, double w, double h, bool active)
        {
            var r = new Rectangle
            {
                Width = w, Height = h,
                Fill = active ? AccentFil : Glass,
                Stroke = active ? Accent : EdgeDeep,
                StrokeThickness = active ? 1.5 : 1.2
            };
            Canvas.SetLeft(r, x); Canvas.SetTop(r, y);
            Root.Children.Add(r);
        }

        const double L = 3, T = 4.5, W = 18, H = 15, gap = 1.4;
        switch (mode)
        {
            case 1:
                Pane(L, T, W, H, true);
                break;
            case 2:   // two side by side
                Pane(L, T, W / 2 - gap / 2, H, true);
                Pane(L + W / 2 + gap / 2, T, W / 2 - gap / 2, H, false);
                break;
            case 3:   // two stacked
                Pane(L, T, W, H / 2 - gap / 2, true);
                Pane(L, T + H / 2 + gap / 2, W, H / 2 - gap / 2, false);
                break;
            case 4:   // quad
                Pane(L, T, W / 2 - gap / 2, H / 2 - gap / 2, true);
                Pane(L + W / 2 + gap / 2, T, W / 2 - gap / 2, H / 2 - gap / 2, false);
                Pane(L, T + H / 2 + gap / 2, W / 2 - gap / 2, H / 2 - gap / 2, false);
                Pane(L + W / 2 + gap / 2, T + H / 2 + gap / 2, W / 2 - gap / 2, H / 2 - gap / 2, false);
                break;
        }
    }

    // ===================== zoom icons =====================
    // A magnifier over a motif that says which zoom it is.
    private void DrawZoom(string kind)
    {
        switch (kind)
        {
            case "extents":
                // dashed frame with outward arrows at the corners
                P("M3.5,3.5 h7 M3.5,3.5 v7 M20.5,3.5 h-7 M20.5,3.5 v7 M3.5,20.5 h7 M3.5,20.5 v-7 M20.5,20.5 h-7 M20.5,20.5 v-7",
                  null, Edge, 1.3);
                Ln(9.5, 9.5, 6, 6, Accent, 1.5); P("M6,9 L6,6 L9,6", null, Accent, 1.4);
                Ln(14.5, 9.5, 18, 6, Accent, 1.5); P("M15,6 L18,6 L18,9", null, Accent, 1.4);
                Ln(9.5, 14.5, 6, 18, Accent, 1.5); P("M6,15 L6,18 L9,18", null, Accent, 1.4);
                Ln(14.5, 14.5, 18, 18, Accent, 1.5); P("M18,15 L18,18 L15,18", null, Accent, 1.4);
                break;

            case "window":
                // dashed pick-window plus a magnifier
                var win = new Rectangle { Width = 13, Height = 10, Stroke = Edge, StrokeThickness = 1.3, Fill = Glass, StrokeDashArray = new DoubleCollection { 2.5, 2 } };
                Canvas.SetLeft(win, 2.5); Canvas.SetTop(win, 4.5);
                Root.Children.Add(win);
                Circ(15, 14.5, 4.6, AccentFil, Accent, 1.6);
                Ln(18.4, 17.9, 21.5, 21, Accent, 1.9);
                break;

            case "object":
                // a highlighted shape with a magnifier
                AddFace(new[] { new Point(3, 12), new Point(8, 4.5), new Point(13, 12), new Point(8, 17) }, AccentFil, Accent, 1.5, false);
                Circ(15.5, 14.5, 4.4, Glass, Edge, 1.5);
                Ln(18.7, 17.7, 21.5, 20.5, Edge, 1.8);
                break;

            // A magnifier with an arrow curving back the way it came.
            case "previous":
                Circ(10.5, 10.5, 6.4, Glass, Edge, 1.6);
                Ln(15.2, 15.2, 21, 21, Edge, 1.9);
                P("M7.4,12.6 a4.2,4.2 0 1 1 2.6,2.9", null, Gold, 1.7);
                P("M5.2,9.7 L7.4,13 L10.4,10.9", null, Gold, 1.5);
                break;
        }
    }

    // ===================== utility icons =====================
    private void DrawRefresh()
    {
        P("M6,11.4 a6,6 0 0 1 10,-3.6", null, Accent, 1.7);
        P("M13.4,6.1 l2.9,1.7 l-1.7,2.9", null, Accent, 1.6);
        P("M18,12.6 a6,6 0 0 1 -10,3.6", null, Accent, 1.7);
        P("M10.6,17.9 l-2.9,-1.7 l1.7,-2.9", null, Accent, 1.6);
    }

    private void DrawSettings()
    {
        var gear = new Polygon { Fill = Glass, Stroke = Edge, StrokeThickness = 1.2, StrokeLineJoin = PenLineJoin.Round };
        for (int i = 0; i < 16; i++)
        {
            double r = (i % 2 == 0) ? 9.2 : 6.4;
            double a = i * Math.PI / 8;
            gear.Points.Add(new Point(12 + r * Math.Cos(a), 12 + r * Math.Sin(a)));
        }
        Root.Children.Add(gear);
        Circ(12, 12, 3, null, Edge, 1.4);
    }

    private void DrawSearch()
    {
        Circ(10.5, 10.5, 4.6, null, Accent, 1.7);
        Ln(14, 14, 19, 19, Accent, 1.9);
    }

    private void DrawChevron()
    {
        P("M8,10.5 L12,14.5 L16,10.5", null, Chevron, 1.6);
    }

    // ===================== primitives =====================
    private void AddFace(Point[] pts, Brush? fill, Brush stroke, double th, bool dash)
    {
        var poly = new Polygon { Stroke = stroke, StrokeThickness = th, StrokeLineJoin = PenLineJoin.Round };
        if (fill != null) poly.Fill = fill;
        if (dash) poly.StrokeDashArray = new DoubleCollection { 2, 1.5 };
        foreach (var p in pts) poly.Points.Add(p);
        Root.Children.Add(poly);
    }

    // ================= Drainage design =================
    //
    // The drainage family reads blue for water and teal for the structures it runs between, which is how
    // the rest of this set already draws a storm system. Each one is the thing the command is about rather
    // than a symbol for it: the hydrology icon is a catchment with its runoff arrow, not a cloud.

    /// <summary>
    /// Hydrology — a catchment with the water coming off it.
    ///
    /// A basin shape with a drop and an arrow, because what the command does is enter areas and what they
    /// shed. A rain cloud would be a picture of weather, which is not what is being entered.
    /// </summary>
    private void DrawHydrology()
    {
        // The catchment: a closed boundary with its low corner at the bottom right.
        P("M3.5,7 L10,4 L20.5,6.5 L21,15 L13,20.5 L4,17 Z", Glass, Teal, 1.4);

        // The fall across it, as two short contours.
        Ln(6, 12.5, 15.5, 10, F("#553FC5B7"), 1.1);
        Ln(7.5, 16, 17.5, 13.5, F("#553FC5B7"), 1.1);

        // And the water leaving at the low point.
        P("M12.5,19.5 L17.5,22.5", null, Accent, 1.8);
        P("M15.4,22.9 L18.2,23 L17.9,20.3", null, Accent, 1.6);
    }

    /// <summary>
    /// Moving an inlet — a basin with the run following it.
    ///
    /// The ghost of where it was is what the icon is about: moving an inlet is not moving a symbol, it is
    /// taking the lines and pipes attached to it along, and the dashed outline is the only way to say so
    /// in twenty-four pixels.
    /// </summary>
    private void DrawDrainMove()
    {
        // Where it was, and the run as it was.
        var ghost = new Ellipse
        {
            Width = 5.6, Height = 5.6,
            Stroke = F("#779AA7B6"), StrokeThickness = 1.2,
            StrokeDashArray = new DoubleCollection { 1.8, 1.4 },
        };
        Canvas.SetLeft(ghost, 3.2);
        Canvas.SetTop(ghost, 14.2);
        Root.Children.Add(ghost);

        Ln(8.8, 17, 20, 17, F("#559AA7B6"), 1.6);

        // Where it is going, and the run following.
        Circ(9.5, 7.5, 3, TealFil, Teal, 1.4);
        Ln(12.5, 7.5, 21, 7.5, Accent, 2.6);
        Ln(12.5, 6.4, 21, 6.4, F("#55FFFFFF"), 0.9);

        // And the move between them.
        P("M6,13.5 L8.4,10", null, Gold, 1.6);
        P("M6.6,10.6 L8.8,9.7 L9.2,12", null, Gold, 1.4);
    }

    /// <summary>Parts library — a drawer of pipe and fittings.</summary>
    private void DrawDrainParts()
    {
        Rect(3, 5, 18, 15, Glass, EdgeDeep, 1.4);
        Ln(3, 10.5, 21, 10.5, EdgeDeep, 1.1);
        Ln(3, 15.5, 21, 15.5, EdgeDeep, 1.1);

        // A length of pipe on the top shelf, a bend on the middle, a basin on the bottom.
        Ln(6, 7.8, 18, 7.8, Accent, 2.6);
        P("M6.5,13.8 L12,13.8 L12,18", null, Accent, 2.2);
        Circ(17.5, 17.8, 2, TealFil, Teal, 1.2);

        // The handle, so it reads as a drawer rather than a table.
        Ln(9, 3, 15, 3, Gold, 2);
    }

    /// <summary>
    /// A branch joining a trunk, which is what adding a branch does.
    ///
    /// The trunk is the heavier line, because that is the distinction: a branch is the smaller run coming
    /// in, and drawing them the same weight loses the only thing the icon is saying.
    /// </summary>
    private void DrawDrainBranch()
    {
        Ln(3, 18, 21, 18, Accent, 3.2);
        Ln(3, 16.6, 21, 16.6, F("#55FFFFFF"), 0.9);

        // The branch, coming in at an angle because that is how one should be built.
        Ln(8, 5, 14.5, 18, F("#7FC4FF"), 2.4);

        AddDot(new Point(14.5, 18), Teal, 3.2);
        AddDot(new Point(8, 5), F("#7FC4FF"), 2.4);
    }

    /// <summary>A fitting — a bend with its joint collars.</summary>
    private void DrawDrainFitting()
    {
        P("M4,19 L4,12 A8,8 0 0 1 12,4 L19,4", null, Accent, 3);

        // The collars at each end, which is what makes it a fitting and not a bent pipe.
        Ln(2.5, 19, 5.5, 19, Gold, 2.6);
        Ln(19, 2.5, 19, 5.5, Gold, 2.6);

        // The angle it turns, marked.
        P("M8,19 A11,11 0 0 0 19,8", null, F("#9AA7B6"), 1);
    }

    /// <summary>
    /// A dissipator — water leaving a pipe onto rock.
    ///
    /// The rock is the point of it. An apron drawn as a plain fan would be an outlet; the stones are what
    /// says something is being done about the velocity.
    /// </summary>
    private void DrawDissipator()
    {
        // The pipe, coming in from the left.
        Ln(2.5, 9, 9, 9, Accent, 3.2);
        Ln(2.5, 7.8, 9, 7.8, F("#55FFFFFF"), 0.9);

        // The flow spreading out of it.
        P("M9.5,9 L20,5 L21,13 L10.5,13 Z", F("#333E8EF7"), F("#773E8EF7"), 1.1);

        // And the rock it lands on.
        foreach (var (x, y, r) in new[]
                 {
                     (12.0, 17.0, 2.1), (16.5, 16.2, 2.4), (20.5, 18.0, 1.9),
                     (14.0, 21.0, 1.8), (18.8, 21.3, 2.0),
                 })
            Circ(x, y, r, F("#4C9AA7B6"), EdgeDeep, 1.1);
    }

    /// <summary>
    /// Analyse — a run with a reading taken off it.
    ///
    /// A gauge over the pipe rather than a magnifying glass, because what the command produces is figures:
    /// capacity, velocity, how hard the run is working.
    /// </summary>
    private void DrawDrainAnalyse()
    {
        Ln(3, 18.5, 21, 18.5, Accent, 3);
        Ln(3, 17.3, 21, 17.3, F("#55FFFFFF"), 0.9);

        // The dial.
        Circ(12, 9, 6.2, Glass, Gold, 1.5);
        P("M7.2,10.6 A6.2,6.2 0 0 1 16.8,10.6", null, GoldFil, 1.6);

        // The needle, over to the right because a run near capacity is what gets looked at.
        Ln(12, 9, 15.6, 5.8, Red, 1.8);
        AddDot(new Point(12, 9), Gold, 2.6);
    }

    /// <summary>
    /// Generate — the design line becoming pipe.
    ///
    /// Dashed on the left and solid on the right, which is the whole operation: a sketch turning into a
    /// run with structures on it.
    /// </summary>
    private void DrawGenerateDrain()
    {
        var sketch = new Line
        {
            X1 = 2.5, Y1 = 12, X2 = 10, Y2 = 12,
            Stroke = F("#7FC4FF"), StrokeThickness = 2,
            StrokeDashArray = new DoubleCollection { 2.2, 1.8 },
            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
        };
        Root.Children.Add(sketch);

        // The arrow across the middle.
        P("M11,12 L14,12", null, Gold, 1.6);
        P("M12.9,10.5 L14.6,12 L12.9,13.5", null, Gold, 1.5);

        // And what it becomes.
        Ln(16, 12, 21.5, 12, Accent, 3.2);
        Ln(16, 10.8, 21.5, 10.8, F("#55FFFFFF"), 0.9);
        Circ(16, 12, 2.6, TealFil, Teal, 1.3);
        Rect(19.6, 17, 4, 4, TealFil, Teal, 1.3);
        Ln(21.6, 14, 21.6, 17, Teal, 1.4);
    }

    /// <summary>Drainage labels — a run with its figures beside it.</summary>
    private void DrawDrainLabels()
    {
        Ln(3, 8, 21, 8, Accent, 2.8);
        Ln(3, 6.9, 21, 6.9, F("#55FFFFFF"), 0.9);

        // The leader down to the text.
        Ln(9, 8, 9, 13, Gold, 1.2);

        // Three lines of label, shortest last, which is how a stacked pipe label reads.
        Ln(5.5, 14.5, 19, 14.5, Edge, 1.8);
        Ln(5.5, 18, 16.5, 18, Edge, 1.8);
        Ln(5.5, 21.5, 12.5, 21.5, Gold, 1.8);
    }

    /// <summary>Schedules — a table with a total ruled off at the bottom.</summary>
    // =========================================================================================
    // The small ribbon buttons on the Civil Design tabs.
    //
    // These 23 drew their Tag in an icon font, because the small-button template shows a glyph
    // when a button names no drawn icon - and the Tags hold command names, so what they actually
    // rendered was a command name in an icon font. Twenty-three buttons of glyph soup.
    //
    // Most of them are a schedule of something, a check over something, or a profile of
    // something, so they share a silhouette and differ in the subject. That is the honest way
    // round: a schedule of manholes and a schedule of valves ARE the same document, and what
    // tells them apart is what is in the right-hand column.
    // =========================================================================================

    /// <summary>
    /// The frame a schedule shares: a ruled grid with a filled heading row, drawn narrow so the
    /// thing being scheduled can stand beside it. The heading takes the discipline's colour.
    /// </summary>
    private void ScheduleFrame(Brush head)
    {
        Rect(2, 5, 11.5, 15, Glass, EdgeDeep, 1.3);
        P("M2,5 L13.5,5 L13.5,8.6 L2,8.6 Z", head, null, 0);
        Ln(2, 8.6, 13.5, 8.6, EdgeDeep, 1.1);
        Ln(2, 12.6, 13.5, 12.6, F("#779AA7B6"), 1);
        Ln(2, 16.4, 13.5, 16.4, F("#779AA7B6"), 1);
        Ln(8.2, 8.6, 8.2, 20, F("#779AA7B6"), 1);
    }

    /// <summary>A list rather than a schedule: ruled lines with no frame, the last one short.</summary>
    private void ListRules(Brush rule)
    {
        Ln(2.5, 6.6, 13.5, 6.6, rule, 1.9);
        Ln(2.5, 10.6, 13.5, 10.6, rule, 1.9);
        Ln(2.5, 14.6, 13.5, 14.6, rule, 1.9);
        Ln(2.5, 18.6, 9.6, 18.6, rule, 1.9);
    }

    /// <summary>
    /// A clipboard with a tick across it, for the three "Check Everything" buttons. The clip takes
    /// the discipline's colour and the tick is drawn large, because the tick is the whole message.
    /// </summary>
    private void ClipboardTick(Brush clip, Brush tick)
    {
        Rect(4.5, 4.6, 14, 16.4, Glass, EdgeDeep, 1.4);
        P("M8.6,3 L14.4,3 L14.4,6.1 L8.6,6.1 Z", clip, EdgeDeep, 1);
        Ln(7, 10, 16, 10, F("#779AA7B6"), 1);
        Ln(7, 13.2, 16, 13.2, F("#779AA7B6"), 1);
        P("M7.6,16.2 L10.6,19.3 L17,12.7", null, tick, 2.3);
    }

    /// <summary>The ground line a profile is read against, falling the way a profile is drawn.</summary>
    private void ProfileGround()
    {
        P("M2,7.4 L8.6,8.8 L15.4,10.6 L22,11.5", null, Edge, 1.5);
    }

    /// <summary>A takeoff counts parts, so the schedule stands beside a fitting.</summary>
    private void DrawDrainTakeoff()
    {
        ScheduleFrame(F("#553B82F6"));
        Circ(18.4, 12, 2.6, AccentFil, AccentDeep, 1.2);
        Ln(18.4, 6.6, 18.4, 9.4, Accent, 1.9);
        Ln(18.4, 14.6, 18.4, 17.4, Accent, 1.9);
    }

    /// <summary>
    /// Out of date: the figures are all still there, they are just no longer true. So the schedule
    /// is drawn whole, with a clock against it, rather than torn or crossed out.
    /// </summary>
    private void DrawDrainStale()
    {
        ScheduleFrame(F("#55E8604E"));
        Circ(17.6, 16.2, 4.5, White, Red, 1.5);
        Ln(17.6, 16.2, 17.6, 13.2, Red, 1.6);
        Ln(17.6, 16.2, 20, 16.2, Red, 1.6);
    }

    /// <summary>
    /// Rebuilt from what is there: the node stays and the ring goes round it. A plain pair of
    /// arrows would say "refresh", which is a different promise - nothing is re-read from a file.
    /// </summary>
    private void DrawDrainRebuild()
    {
        Circ(12, 12, 3, AccentFil, AccentDeep, 1.3);
        P("M5.3,10.8 a6.9,6.9 0 0 1 11.5,-4.2", null, Accent, 1.8);
        P("M14,4.4 l3.4,2 l-2,3.4", null, Accent, 1.7);
        P("M18.7,13.2 a6.9,6.9 0 0 1 -11.5,4.2", null, Accent, 1.8);
        P("M10,19.6 l-3.4,-2 l2,-3.4", null, Accent, 1.7);
    }

    /// <summary>
    /// What changed, not merely that something did - so one line added in green and one taken away
    /// in red, against the list they happened to.
    /// </summary>
    private void DrawDrainLog()
    {
        ListRules(F("#889AA7B6"));
        Ln(16.2, 8.4, 21.8, 8.4, Green, 2.1);
        Ln(19, 5.6, 19, 11.2, Green, 2.1);
        Ln(16.2, 16.4, 21.8, 16.4, Red, 2.1);
    }

    /// <summary>A legend is a swatch and what it means, three times over.</summary>
    private void DrawDrainLegend()
    {
        Rect(2.4, 5, 19.2, 14.6, Glass, EdgeDeep, 1.3);
        Ln(4.8, 8.8, 8.4, 8.8, Accent, 2.2);
        Ln(10.2, 8.8, 19.2, 8.8, F("#889AA7B6"), 1.4);
        Circ(6.6, 12.4, 1.8, GreenFil, F("#2F8C49"), 1.2);
        Ln(10.2, 12.4, 19.2, 12.4, F("#889AA7B6"), 1.4);
        P("M4.8,17.4 L8.4,17.4 L6.6,14.6 Z", GoldFil, GoldDeep, 1.2);
        Ln(10.2, 16.2, 19.2, 16.2, F("#889AA7B6"), 1.4);
    }

    /// <summary>Drawn again: the run is there, and a pen goes back over it.</summary>
    private void DrawDrainRedraw()
    {
        Ln(2.4, 18.4, 21.6, 18.4, Accent, 2);
        Circ(6.6, 18.4, 1.8, AccentFil, AccentDeep, 1.1);
        Circ(16.6, 18.4, 1.8, AccentFil, AccentDeep, 1.1);
        P("M7.4,13.4 L16.4,4.4 L19.4,7.4 L10.4,16.4 L6.4,17.4 Z", GoldFil, GoldDeep, 1.3);
        Ln(16.4, 4.4, 19.4, 7.4, GoldDeep, 1.2);
    }

    /// <summary>
    /// A sewer profile: the ground, the invert falling under it, and a manhole riser standing on
    /// the pipe. The riser is what makes it a sewer profile rather than any other long section.
    /// </summary>
    private void DrawSewerProfile()
    {
        ProfileGround();

        // The invert, falling the way a sewer does, drawn thin so the structure on it reads.
        Ln(2.4, 18.6, 21.6, 14.8, Green, 1.8);

        // The manhole standing on it, in structure grey rather than pipe green: a green riser on a
        // green pipe merged into one shape, and the ground line across its top made a letter T.
        Rect(10.9, 11.2, 2.8, 5.4, F("#DDE3E9EF"), F("#6E7D8C"), 1.3);
        Ln(10.1, 11.2, 14.5, 11.2, F("#5A6775"), 1.6);
    }

    /// <summary>
    /// A schedule of structures, so a manhole stands beside it - drawn as a cover in plan, a rim
    /// with the lid inside it. A circle with a line across it read as a no-entry sign.
    /// </summary>
    private void DrawManholeSchedule()
    {
        Circ(18.2, 12, 3.4, GreenFil, F("#2F8C49"), 1.4);
        Circ(18.2, 12, 1.7, F("#AA2F8C49"), F("#2F8C49"), 1.1);
        ScheduleFrame(F("#554CBF6A"));
    }

    /// <summary>
    /// A schedule of sewer runs: the pipe itself, open at both ends with a joint across it. Closing
    /// the left end turned the two walls into a bracket.
    /// </summary>
    private void DrawSewerSchedule()
    {
        // A filled band with a joint across it. Two separate walls read as a bracket whichever end
        // was closed, because at this size the eye joins them anyway.
        Rect(14.6, 9.8, 7.4, 4.4, GreenFil, F("#2F8C49"), 1.3);
        Ln(18.6, 9.8, 18.6, 14.2, F("#2F8C49"), 1.3);
        ScheduleFrame(F("#554CBF6A"));
    }

    /// <summary>A loading schedule: what comes down onto the run, over the run.</summary>
    private void DrawSewerLoadTable()
    {
        ScheduleFrame(F("#554CBF6A"));
        Ln(15.4, 16.4, 21.6, 16.4, Green, 2);
        P("M18.5,5.6 L18.5,13.2", null, GoldDeep, 1.9);
        P("M15.9,10.4 L18.5,13.4 L21.1,10.4", null, GoldDeep, 1.9);
    }

    /// <summary>The same thing as a list rather than a schedule, which is what the button says.</summary>
    private void DrawSewerLoadList()
    {
        ListRules(F("#889AA7B6"));
        P("M18.4,5.6 L18.4,12.8", null, GoldDeep, 1.9);
        P("M15.8,10 L18.4,13 L21,10", null, GoldDeep, 1.9);
        Ln(15.2, 16.4, 21.6, 16.4, Green, 2);
    }

    /// <summary>Everything checked, in sewer green.</summary>
    private void DrawSewerCheck() => ClipboardTick(F("#554CBF6A"), F("#2F8C49"));

    /// <summary>
    /// A pressure profile: the ground, the main running level beneath it, and a gauge tapped into
    /// it. A pressure main does not fall to a grade, which is the whole difference from a sewer.
    /// </summary>
    private void DrawPressureProfile()
    {
        ProfileGround();
        Ln(2.4, 17.6, 21.6, 17.6, Ice, 2.2);
        Circ(12, 13.4, 2.5, IceFil, F("#3A7CB8"), 1.3);
        Ln(12, 13.4, 13.5, 12.2, F("#2E5F8C"), 1.3);
        Ln(12, 15.9, 12, 17.6, F("#3A7CB8"), 1.4);
    }

    /// <summary>A schedule of fittings, so a valve stands beside it.</summary>
    private void DrawValveSchedule()
    {
        ScheduleFrame(F("#555FA8EE"));
        P("M15.6,8.8 L21.4,15.4 L21.4,8.8 L15.6,15.4 Z", IceFil, F("#3A7CB8"), 1.3);
        Ln(18.5, 6.4, 18.5, 8.8, F("#3A7CB8"), 1.6);
    }

    /// <summary>A schedule of mains: the pipe, with the pressure in it.</summary>
    private void DrawPressureSchedule()
    {
        ScheduleFrame(F("#555FA8EE"));
        Ln(15.2, 9.8, 21.8, 9.8, Ice, 2);
        Ln(15.2, 14.2, 21.8, 14.2, Ice, 2);
        Circ(18.5, 12, 1.6, IceFil, F("#3A7CB8"), 1.1);
    }

    /// <summary>
    /// Thrust blocks: the main turns, and the block is cast in behind the bend to take the push.
    /// Drawn as the bend with the wedge behind it, because that is what the schedule sizes.
    /// </summary>
    private void DrawThrustSchedule()
    {
        ScheduleFrame(F("#555FA8EE"));
        P("M15.4,12.6 L21.6,12.6 L21.6,17.4 Z", F("#99B9C4CE"), F("#6E7D8C"), 1.2);
        P("M15.4,6.6 L15.4,12.6 L21.6,12.6", null, Ice, 2.1);
    }

    /// <summary>A demand list, and what a demand is: water drawn off.</summary>
    private void DrawWaterDemandList()
    {
        ListRules(F("#889AA7B6"));
        P("M18.4,5.8 C21.3,9.8 21.5,12.2 18.4,12.2 C15.3,12.2 15.5,9.8 18.4,5.8 Z",
          IceFil, F("#3A7CB8"), 1.2);
        Ln(15.2, 15.8, 21.6, 15.8, Ice, 2);
    }

    /// <summary>Everything checked, in pressure blue.</summary>
    private void DrawPressureCheck() => ClipboardTick(F("#555FA8EE"), F("#2E6FA8"));

    /// <summary>A list of uses, counted in stalls.</summary>
    private void DrawParkingUseList()
    {
        ListRules(F("#889AA7B6"));

        // A bay rather than a filled block: two stripes and the head of the stall, which is how a
        // stall is drawn on a plan. Filled, it read as a cabinet door.
        Ln(16, 7.4, 16, 16.8, Violet, 2);
        Ln(21.4, 7.4, 21.4, 16.8, Violet, 2);
        Ln(16, 7.4, 21.4, 7.4, F("#7A4FC4"), 1.6);
    }

    /// <summary>Everything checked, in parking violet.</summary>
    private void DrawParkingCheck() => ClipboardTick(F("#55A87BF0"), F("#7A4FC4"));

    /// <summary>
    /// A table taken off the sheet. The figures are not edited and nothing is renumbered - the
    /// table goes - so it is the whole document that is struck through.
    /// </summary>
    private void DrawTableErase()
    {
        ScheduleFrame(F("#553B82F6"));
        Ln(14.4, 8.4, 21.8, 15.8, Red, 2.3);
        Ln(21.8, 8.4, 14.4, 15.8, Red, 2.3);
    }

    /// <summary>
    /// Bubbles that have been dragged off where the note put them: the empty place they left, and
    /// the bubble where it is now.
    /// </summary>
    private void DrawNoteMoved()
    {
        // Where it was, left empty, and where it has been dragged to. The arrow runs corner to
        // corner between them and is drawn clear of both: tucked against the bubble it read as the
        // handle of a magnifier.
        Circ(6.4, 17, 3.6, F("#22D4DCE6"), F("#99D4DCE6"), 1.3);
        Circ(17.4, 7, 4.3, GoldFil, GoldDeep, 1.4);
        Ln(8.6, 14.2, 13.2, 9.6, GoldDeep, 1.8);
        P("M10.2,9.2 L13.8,9 L13.6,12.6", null, GoldDeep, 1.8);
    }

    /// <summary>And put back where the note says they go, which is the other button.</summary>
    private void DrawNoteReset()
    {
        // Going back, not merely going somewhere - so the arrow curves the way an undo does. The
        // straight diagonal was the moved icon mirrored, and the two were a pair of near-identical
        // arrows into a ball.
        Circ(17.6, 16.8, 3.2, F("#22D4DCE6"), F("#99D4DCE6"), 1.3);
        Circ(8.2, 8.2, 4.3, GoldFil, GoldDeep, 1.4);

        // The sweep goes wide of both circles. Drawn at a tight radius it curled into the bubble
        // and the whole icon read as a comma.
        P("M16.4,20.2 a9,9 0 0 1 -8.2,-7", null, GoldDeep, 1.9);
        P("M5.6,14.4 l2.7,-1.4 l1.5,2.6", null, GoldDeep, 1.8);
    }

    private void DrawDrainSchedule()
    {
        Rect(3, 4, 18, 17, Glass, EdgeDeep, 1.4);

        // The heading row, filled, because that is what makes it a schedule and not a frame.
        P("M3,4 L21,4 L21,8 L3,8 Z", F("#333E8EF7"), null, 0);
        Ln(3, 8, 21, 8, Accent, 1.4);

        // Two columns and three rows of figures.
        Ln(13, 4, 13, 21, EdgeDeep, 1);
        Ln(3, 12, 21, 12, F("#779AA7B6"), 1);
        Ln(3, 16, 21, 16, F("#779AA7B6"), 1);

        // And the total, ruled and in gold.
        Ln(13.8, 18.5, 20.2, 18.5, Gold, 1.8);
        Ln(13.8, 17, 20.2, 17, Gold, 1);
    }

    /// <summary>
    /// The network tree — a trunk with branches, the way the tree panel lists one.
    ///
    /// Drawn as the topology rather than as a list, because that is what it is: a run with things hanging
    /// off it, and a list is only how it happens to be shown.
    /// </summary>
    private void DrawDrainTree()
    {
        // The trunk, down the left.
        Ln(5, 3.5, 5, 20.5, Accent, 2.4);

        // Three branches off it, each with its node.
        foreach (double y in new[] { 7.0, 13.0, 19.0 })
        {
            Ln(5, y, 13, y, F("#7FC4FF"), 1.8);
            Circ(15.5, y, 2.4, TealFil, Teal, 1.2);
        }

        AddDot(new Point(5, 3.5), Teal, 3.4);
    }

    /// <summary>
    /// The warnings panel — a list with its worst item flagged.
    ///
    /// Three rows with the top one in red, because the list is ordered worst first and that ordering is
    /// the thing worth drawing.
    /// </summary>
    private void DrawDrainWarnings()
    {
        Rect(3, 4, 18, 17, Glass, EdgeDeep, 1.4);

        // The fault, at the top.
        P("M7,10.5 L9.6,6 L12.2,10.5 Z", RedFil, Red, 1.2);
        Ln(14, 8.2, 19, 8.2, Red, 1.8);

        // Then a warning, then something merely worth knowing.
        Circ(9.6, 14, 2.1, GoldFil, Gold, 1.1);
        Ln(14, 14, 19, 14, Gold, 1.6);

        Circ(9.6, 18.5, 1.8, F("#4C9AA7B6"), EdgeDeep, 1.1);
        Ln(14, 18.5, 17.5, 18.5, EdgeDeep, 1.4);
    }

    /// <summary>
    /// The hydraulic profile — inverts along a run with the grade line over them.
    ///
    /// The grade line above the pipe is the whole point of a storm profile, so it is the thing drawn in
    /// gold. A profile without it is a long section of a trench.
    /// </summary>
    private void DrawDrainProfile()
    {
        // The ground over the top.
        P("M2.5,6 L8,5 L15,7 L21.5,6", null, F("#889AA7B6"), 1.2);

        // The run, falling to the right, with a structure at each break.
        P("M4,12 L11,14.5 L20,19", null, Accent, 2.8);

        Ln(4, 12, 4, 6.2, Teal, 1.6);
        Ln(11, 14.5, 11, 6.5, Teal, 1.6);
        Ln(20, 19, 20, 6.2, Teal, 1.6);

        // And the hydraulic grade line over it.
        var hgl = new Polyline
        {
            Stroke = Gold, StrokeThickness = 1.6,
            StrokeDashArray = new DoubleCollection { 2.4, 1.8 },
            Points = new PointCollection { new Point(4, 10), new Point(11, 12.3), new Point(20, 16.6) },
        };
        Root.Children.Add(hgl);
    }

    private void AddDot(Point c, Brush fill, double d)
    {
        var e = new Ellipse { Width = d, Height = d, Fill = fill };
        Canvas.SetLeft(e, c.X - d / 2); Canvas.SetTop(e, c.Y - d / 2);
        Root.Children.Add(e);
    }

    private void Ln(double x1, double y1, double x2, double y2, Brush s, double th)
    {
        var l = new Line { X1 = x1, Y1 = y1, X2 = x2, Y2 = y2, Stroke = s, StrokeThickness = th, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
        Root.Children.Add(l);
    }

    private void Circ(double cx, double cy, double r, Brush? fill, Brush? stroke, double th)
    {
        var e = new Ellipse { Width = r * 2, Height = r * 2, StrokeThickness = th };
        if (fill != null) e.Fill = fill;
        if (stroke != null) e.Stroke = stroke;
        Canvas.SetLeft(e, cx - r); Canvas.SetTop(e, cy - r);
        Root.Children.Add(e);
    }

    // ================= Annotate =================
    // Dimensions read as ice-blue witness and dimension lines; the survey labels put
    // the thing being measured in its own colour with the callout in gold.

    /// <summary>
    /// Point cloud icons. They share one scatter of dots so the family reads as a
    /// scan, with the tool drawn over the top of it.
    /// </summary>
    private void DrawCloudIcon(string variant)
    {
        // A fixed scatter — hand-placed rather than random, so the icons are stable.
        var scatter = new[]
        {
            (4.5, 15.0), (7.0, 11.5), (6.0, 18.5), (9.5, 15.5), (9.0, 8.5),
            (12.0, 12.5), (12.5, 19.0), (15.0, 9.0), (15.5, 16.0), (18.5, 12.0),
            (18.0, 18.5), (20.5, 8.5), (21.0, 15.5), (3.5, 11.0), (7.5, 21.5),
        };

        void Dots(Brush fill, double r = 1.15, double skip = 0)
        {
            for (int i = 0; i < scatter.Length; i++)
            {
                if (skip > 0 && i % (int)skip != 0) continue;
                Circ(scatter[i].Item1, scatter[i].Item2, r, fill, null, 0);
            }
        }

        switch (variant)
        {
            // Scan dots landing from a file above.
            case "CloudImport":
                Dots(Violet);
                P("M12,2.5 L12,7.5", null, Teal, 1.8);
                P("M9.4,5.2 L12,8 L14.6,5.2", null, Teal, 1.8);
                break;

            // Scan with a tally badge.
            case "CloudInfo":
                Dots(Violet, 1.05, 0);
                Circ(18.5, 6.5, 4.3, GoldFil, GoldDeep, 1.3);
                Ln(18.5, 5.2, 18.5, 8.7, F("#FF20242B"), 1.5);
                Ln(18.5, 3.9, 18.5, 3.95, F("#FF20242B"), 1.5);
                break;

            case "CloudRemove":
                Dots(Violet, 1.05);
                Ln(15.5, 4.5, 22, 11, Red, 2.2);
                Ln(22, 4.5, 15.5, 11, Red, 2.2);
                break;

            // The same scatter, run through a colour ramp.
            case "CloudColour":
                Circ(4.5, 15, 1.3, F("#3B82F6"), null, 0);
                Circ(7, 11.5, 1.3, F("#3FC5B7"), null, 0);
                Circ(6, 18.5, 1.3, F("#3B82F6"), null, 0);
                Circ(9.5, 15.5, 1.3, F("#4CBF6A"), null, 0);
                Circ(9, 8.5, 1.3, F("#3FC5B7"), null, 0);
                Circ(12, 12.5, 1.3, F("#4CBF6A"), null, 0);
                Circ(12.5, 19, 1.3, F("#8FBF63"), null, 0);
                Circ(15, 9, 1.3, F("#F5B840"), null, 0);
                Circ(15.5, 16, 1.3, F("#F5B840"), null, 0);
                Circ(18.5, 12, 1.3, F("#E8604E"), null, 0);
                Circ(18, 18.5, 1.3, F("#E0A458"), null, 0);
                Circ(21, 15.5, 1.3, F("#E8604E"), null, 0);
                break;

            // Dense on the left, thinned on the right.
            case "CloudDensity":
                for (int i = 0; i < 5; i++)
                    for (int j = 0; j < 5; j++)
                        Circ(3.5 + i * 1.7, 7 + j * 1.7, 0.75, Violet, null, 0);
                for (int i = 0; i < 3; i++)
                    for (int j = 0; j < 3; j++)
                        Circ(15 + i * 3.1, 8 + j * 3.1, 1.2, Teal, null, 0);
                break;

            // Scan under an eye.
            case "CloudShow":
                Dots(Violet, 1.0);
                P("M3.5,5.5 q8.5,-6 17,0 q-8.5,6 -17,0", Glass, Teal, 1.5);
                Circ(12, 5.5, 1.7, TealFil, Teal, 1.0);
                break;

            // A plane laid across the scatter.
            case "CloudPlane":
                Dots(Violet, 1.0);
                AddFace(new[] { new Point(3, 13.5), new Point(12, 8.5), new Point(21, 12), new Point(12, 17) },
                        G("#66FFD877", "#33EDA92F"), Gold, 1.5, false);
                break;

            // A line fitted down a run of dots.
            case "CloudLine":
                Dots(Violet, 1.0);
                Ln(3.5, 19, 20.5, 6.5, Gold, 2.2);
                break;

            // A traced run of picked vertices.
            case "CloudTrace":
                Dots(Violet, 0.95);
                P("M4,19 L9.5,12.5 L15,15.5 L20.5,7.5", null, Gold, 2.0);
                Circ(4, 19, 1.6, GoldFil, GoldDeep, 1.1);
                Circ(9.5, 12.5, 1.6, GoldFil, GoldDeep, 1.1);
                Circ(15, 15.5, 1.6, GoldFil, GoldDeep, 1.1);
                Circ(20.5, 7.5, 1.6, GoldFil, GoldDeep, 1.1);
                break;

            // Three picks with the triangle they fix.
            case "Cloud3Point":
                Dots(Violet, 0.95);
                AddFace(new[] { new Point(5, 19), new Point(12, 6), new Point(19.5, 16.5) },
                        G("#66FFD877", "#33EDA92F"), Gold, 1.5, false);
                Circ(5, 19, 1.8, GoldFil, GoldDeep, 1.2);
                Circ(12, 6, 1.8, GoldFil, GoldDeep, 1.2);
                Circ(19.5, 16.5, 1.8, GoldFil, GoldDeep, 1.2);
                break;

            // The scatter above, ground contours pulled out below.
            case "CloudSnapshot":
                for (int i = 0; i < scatter.Length; i++)
                    if (scatter[i].Item2 < 14) Circ(scatter[i].Item1, scatter[i].Item2 - 2, 1.05, Violet, null, 0);
                Ln(12, 12.5, 12, 15.5, Teal, 1.6);
                P("M9.8,13.6 L12,16 L14.2,13.6", null, Teal, 1.6);
                P("M2.5,19 q4.5,-3.2 9.5,-0.5 q5,2.7 9.5,-1.3", null, Green, 1.9);
                P("M2.5,22.5 q4.5,-3.2 9.5,-0.5 q5,2.7 9.5,-1.3", null, Green, 1.5);
                break;

            // Scatter cut by a section line, with the cut shown beside it.
            case "CloudSection":
                Dots(Violet, 1.0);
                Ln(7, 2.5, 7, 21.5, Red, 1.6);
                Ln(17, 2.5, 17, 21.5, Red, 1.6);
                P("M4.5,17 q3,-4 6,-2.5 q3.5,1.5 6,-3.5 q3,-2.5 3,-2.5", null, Gold, 2.0);
                break;
        }
    }

    private void DrawAnnotateIcon(string variant)
    {
        var dim = F("#7FC4FF");
        var callout = Gold;

        /// A dimension line with a solid arrowhead at each end.
        void DimLine(double x1, double y1, double x2, double y2, Brush b, double head = 3.2)
        {
            Ln(x1, y1, x2, y2, b, 1.5);
            var d = new Vector(x2 - x1, y2 - y1);
            if (d.Length < 1e-6) return;
            d.Normalize();
            var s = new Vector(-d.Y, d.X) * (head * 0.36);
            AddFace(new[] { new Point(x1, y1),
                            new Point(x1 + d.X * head + s.X, y1 + d.Y * head + s.Y),
                            new Point(x1 + d.X * head - s.X, y1 + d.Y * head - s.Y) }, b, b, 0.6, false);
            AddFace(new[] { new Point(x2, y2),
                            new Point(x2 - d.X * head + s.X, y2 - d.Y * head + s.Y),
                            new Point(x2 - d.X * head - s.X, y2 - d.Y * head - s.Y) }, b, b, 0.6, false);
        }

        switch (variant)
        {
            case "text":
                Txt("A", 3.4, 4.2, Edge, 17);
                Ln(15.5, 18.5, 21.5, 18.5, callout, 1.6);
                Ln(15.5, 14.5, 21.5, 14.5, Dim, 1.3);
                Ln(15.5, 10.5, 21.5, 10.5, Dim, 1.3);
                return;

            case "leader":
                Ln(3, 19, 10, 12, callout, 1.8);
                AddFace(new[] { new Point(3, 19), new Point(6.6, 15.2), new Point(7.6, 17) },
                        callout, callout, 0.6, false);
                Ln(10, 12, 21, 12, callout, 1.8);
                Ln(11.5, 8, 21, 8, Edge, 1.5);
                Ln(11.5, 4.5, 18, 4.5, Dim, 1.3);
                return;

            case "style":
                Txt("A", 2.8, 5.4, Edge, 14);
                Circ(16.5, 8, 4.4, null, Accent, 1.6);
                for (int i = 0; i < 6; i++)
                {
                    double t = i * Math.PI / 3;
                    Ln(16.5 + Math.Cos(t) * 4.4, 8 + Math.Sin(t) * 4.4,
                       16.5 + Math.Cos(t) * 6.2, 8 + Math.Sin(t) * 6.2, Accent, 1.4);
                }
                Ln(3, 20, 21, 20, Dim, 1.3);
                return;

            case "linear":
                Ln(4, 6, 4, 17, Dim, 1.1);          // witness lines
                Ln(20, 6, 20, 17, Dim, 1.1);
                DimLine(4, 14, 20, 14, dim);
                Txt("12", 9.4, 5.4, callout, 8.5);
                return;

            case "aligned":
                Ln(4, 19, 8, 15, Dim, 1.1);
                Ln(18, 9, 22, 5, Dim, 1.1);
                DimLine(5.6, 17.4, 19.6, 6.6, dim);
                Txt("L", 4.8, 4.6, callout, 9);
                return;

            case "angular":
                Ln(4, 19, 21, 19, Dim, 1.5);
                Ln(4, 19, 17.5, 6, Dim, 1.5);
                P("M14,19 A10,10 0 0 0 11.4,12.1", null, dim, 1.6);
                Txt("45", 12.4, 13.6, callout, 8);
                return;

            case "radius":
                Circ(11, 13, 8, null, Dim, 1.4);
                DimLine(11, 13, 16.7, 7.3, dim, 3);
                Txt("R", 12.2, 14.2, callout, 8.5);
                return;

            case "diameter":
                Circ(12, 12, 8.2, null, Dim, 1.4);
                DimLine(6.2, 17.8, 17.8, 6.2, dim, 3);
                Txt("Ø", 3.4, 3.2, callout, 9);
                return;

            case "spot":
                // the cross a spot height is marked with, plus its value
                Ln(5.5, 15.5, 12.5, 15.5, Green, 1.8);
                Ln(9, 12, 9, 19, Green, 1.8);
                Txt("412", 11.6, 5.4, callout, 8.5);
                Ln(11.4, 14.2, 21, 14.2, Dim, 1);
                return;

            case "bearing":
                Ln(4, 19, 20, 7, Teal, 2.1);
                AddDot(new Point(4, 19), callout, 3.4);
                AddDot(new Point(20, 7), callout, 3.4);
                // north arrow the bearing is measured from
                Ln(4, 19, 4, 8, EdgeDeep, 1.2);
                P("M2.7,10.4 L4,7.6 L5.3,10.4", null, EdgeDeep, 1.2);
                P("M4,13.6 A6.2,6.2 0 0 1 8.8,15.9", null, callout, 1.3);
                return;

            case "slope":
                Ln(3, 18, 21, 7, ground2(), 2.1);
                Ln(3, 18, 21, 18, Dim, 1.1);
                Ln(21, 7, 21, 18, Dim, 1.1);
                Txt("%", 8.2, 8.2, callout, 9);
                return;

            case "area":
                AddFace(new[] { new Point(3.5, 7), new Point(15.5, 4.5), new Point(20.5, 15), new Point(7, 19.5) },
                        F("#553FC5B7"), Teal, 1.7, false);
                Txt("SF", 8.6, 9.4, callout, 8);
                return;

            case "erase":
                Txt("A", 3, 5.4, Dim, 14);
                Ln(12.5, 8, 21.5, 17, Red, 2.2);
                Ln(21.5, 8, 12.5, 17, Red, 2.2);
                return;
        }

        Brush ground2() => F("#8FBF63");
    }

    // ================= Sections =================
    // Built around two motifs: an alignment crossed by station lines in plan, and a
    // framed section with the ground line inside it.

    private void DrawSectionIcon(string variant)
    {
        var align = F("#6FA8FF");
        var station = F("#F5B840");
        var ground = F("#8FBF63");

        switch (variant)
        {
            case "sample":
                // alignment with a run of section lines across it
                P("M2.5,18 Q9,17 13,12 T21.5,6", null, align, 2);
                foreach (var (x, y, dx, dy) in new[]
                    { (5.4, 17.4, 1.6, 3.4), (10.2, 15.0, 2.6, 2.6), (14.6, 10.4, 3.2, 1.8), (19.2, 7.4, 3.4, 1.4) })
                    Ln(x - dx, y - dy, x + dx, y + dy, station, 1.5);
                return;

            case "station":
                P("M2.5,18 Q9,17 13,12 T21.5,6", null, Dim, 1.5);
                Ln(9.6, 18.4, 16.4, 11.6, station, 2.2);
                AddDot(new Point(13, 15), station, 3.8);
                return;

            case "swath":
                Ln(12, 3, 12, 21, align, 1.8);
                Ln(3, 12, 21, 12, station, 1.8);
                P("M5.4,9.6 L3,12 L5.4,14.4", null, station, 1.5);
                P("M18.6,9.6 L21,12 L18.6,14.4", null, station, 1.5);
                return;

            case "view":
                DrawSectionFrame(ground);
                return;

            case "update":
                DrawSectionFrame(Dim);
                P("M16.6,4.6 A6,6 0 1 1 8.6,4.4", null, Accent, 1.9);
                P("M14.2,3.2 L17.1,4.4 L16.1,7.4", null, Accent, 1.7);
                return;

            case "clear":
                DrawSectionFrame(Dim);
                Ln(7, 6, 17, 16, Red, 2.2);
                Ln(17, 6, 7, 16, Red, 2.2);
                return;

            case "cutfill":
            {
                // existing ground over a design grade, with the cut and fill shaded
                AddFace(new[] { new Point(3, 16), new Point(9, 10), new Point(15, 13), new Point(21, 7),
                                new Point(21, 14), new Point(3, 14) },
                        F("#55E8604E"), null!, 0, false);
                P("M3,16 L9,10 L15,13 L21,7", null, ground, 2.1);
                Ln(3, 14, 21, 14, Gold, 2);
                Txt("C", 8.4, 4.6, Red, 8);
                Txt("F", 14.2, 15.4, Accent, 8);
                return;
            }

            case "table":
                AddFace(new[] { new Point(3, 4.5), new Point(21, 4.5), new Point(21, 19.5), new Point(3, 19.5) },
                        PaperFil, EdgeDeep, 1.4, false);
                P("M3,8.5 H21", null, Accent, 1.6);
                Ln(10, 4.5, 10, 19.5, EdgeDeep, 1);
                Ln(15.5, 4.5, 15.5, 19.5, EdgeDeep, 1);
                Ln(3, 12.2, 21, 12.2, EdgeDeep, 1);
                Ln(3, 15.9, 21, 15.9, EdgeDeep, 1);
                return;
        }
    }

    /// <summary>The framed cross-section motif the view icons share.</summary>
    private void DrawSectionFrame(Brush groundLine)
    {
        Ln(3.5, 4, 3.5, 19, EdgeDeep, 1.5);      // elevation axis
        Ln(3.5, 19, 21, 19, EdgeDeep, 1.5);      // offset axis
        for (int i = 1; i <= 3; i++) Ln(3.5, 19 - i * 4, 21, 19 - i * 4, Dim, 0.8);
        Ln(12.5, 4, 12.5, 19, Dim, 0.9);         // centreline
        P("M4,15.5 L9,11 L14,13.5 L20.5,7.5", null, groundLine, 2.1);
    }

    // ================= Surfaces =================
    // Every surface icon is built on the same little triangulated patch, so the set
    // reads as one family; the action is the coloured motif laid over it.

    private static readonly Point[] TinA = { new(2.5, 17), new(9, 8.5), new(13.5, 16) };
    private static readonly Point[] TinB = { new(9, 8.5), new(16.5, 6.5), new(13.5, 16) };
    private static readonly Point[] TinC = { new(13.5, 16), new(16.5, 6.5), new(21.5, 14.5) };

    /// <summary>The base TIN patch every surface icon sits on.</summary>
    private void DrawTinPatch(Brush stroke, Brush? fill, double th = 1.5)
    {
        AddFace(TinA, fill, stroke, th, false);
        AddFace(TinB, fill, stroke, th, false);
        AddFace(TinC, fill, stroke, th, false);
    }

    private void DrawSurfaceIcon(string variant)
    {
        var earth = G("#A8C98A", "#6E9B54");
        var mesh = F("#8FBF63");

        switch (variant)
        {
            case "tin":
                DrawTinPatch(mesh, earth, 1.7);
                foreach (var p in new[] { TinA[0], TinA[1], TinB[1], TinC[2], TinA[2] }) AddDot(p, Gold, 2.6);
                return;

            case "new":
                DrawTinPatch(mesh, earth);
                AddDot(new Point(18.5, 6), Green, 9);
                Ln(18.5, 2.6, 18.5, 9.4, White, 1.8);
                Ln(15.1, 6, 21.9, 6, White, 1.8);
                return;

            case "contour":
                // nested contour rings over the patch
                DrawTinPatch(Dim, null, 1.1);
                P("M3,18.5 q6,-7 9,-6.5 q6,0.5 9,-4.5", null, Gold, 1.7);
                P("M5,20.5 q6,-6 10,-5 q5,0.5 7.5,-3", null, GoldDeep, 1.4);
                P("M6,14.5 q4,-4 7,-3.6 q4,0.4 6,-2.4", null, Gold, 1.4);
                return;

            case "slope":
                DrawTinPatch(mesh, earth, 1.3);
                Ln(5, 19, 18, 7, Accent, 2.2);
                P("M13.6,7.4 L18.6,6.9 L18.2,11.9", null, Accent, 2);
                Txt("%", 4.4, 4.2, Accent, 8);
                return;

            case "elev":
                DrawTinPatch(mesh, earth, 1.3);
                Ln(12, 4, 12, 13, Gold, 1.8);
                P("M10.2,6 L12,3.4 L13.8,6", null, Gold, 1.6);
                AddDot(new Point(12, 13.5), Gold, 3.6);
                return;

            case "rebuild":
                DrawTinPatch(mesh, earth, 1.3);
                P("M17.4,4.6 A7,7 0 1 1 7.4,5.4", null, Accent, 2);
                P("M14.6,3.2 L17.9,4.5 L16.8,7.9", null, Accent, 1.8);
                return;

            case "current":
                DrawTinPatch(mesh, earth, 1.3);
                AddDot(new Point(18, 6.5), Green, 9);
                P("M15.6,6.6 L17.3,8.5 L20.4,4.6", null, White, 2);
                return;

            case "mask":
                DrawTinPatch(Dim, null, 1.2);
                AddFace(new[] { new Point(7.5, 6.5), new Point(19, 6.5), new Point(19, 15), new Point(7.5, 15) },
                        F("#66E8604E"), Red, 1.6, true);
                return;

            case "boundary":
                DrawTinPatch(mesh, earth, 1.2);
                AddFace(new[] { new Point(2.5, 4.5), new Point(21.5, 4.5), new Point(21.5, 19.5), new Point(2.5, 19.5) },
                        null, Teal, 1.8, true);
                return;

            case "smooth":
                DrawTinPatch(Dim, null, 1.1);
                P("M2.5,17 q4,-9 9,-6 q5,3 10,-5", null, Accent, 2.3);
                return;

            case "simplify":
                DrawTinPatch(Dim, null, 1.1);
                Ln(2.5, 17, 21.5, 7, Accent, 2);
                AddDot(new Point(2.5, 17), Green, 3.6);
                AddDot(new Point(21.5, 7), Green, 3.6);
                foreach (var x in new[] { 8.5, 14.0 })
                {
                    double y = 17 - (x - 2.5) * 10 / 19;
                    Ln(x - 2, y - 2, x + 2, y + 2, Red, 1.4);
                    Ln(x + 2, y - 2, x - 2, y + 2, Red, 1.4);
                }
                return;

            case "raise":
                DrawTinPatch(mesh, earth, 1.3);
                Ln(12, 12, 12, 3.5, Gold, 2);
                P("M9.6,5.9 L12,3 L14.4,5.9", null, Gold, 1.8);
                Ln(12, 16, 12, 21, GoldDeep, 1.5);
                P("M9.9,18.6 L12,21.2 L14.1,18.6", null, GoldDeep, 1.4);
                return;

            case "addline":
                DrawTinPatch(Dim, null, 1.1);
                Ln(4, 16, 20, 8, Green, 2.3);
                AddDot(new Point(4, 16), Gold, 3.6);
                AddDot(new Point(20, 8), Gold, 3.6);
                return;

            case "swap":
                // the two diagonals of a quad, one live and one ghosted
                AddFace(new[] { new Point(3.5, 6), new Point(20.5, 6), new Point(20.5, 18), new Point(3.5, 18) },
                        null, Dim, 1.3, false);
                Ln(3.5, 6, 20.5, 18, Green, 2.1);
                var old = new Line { X1 = 20.5, Y1 = 6, X2 = 3.5, Y2 = 18, Stroke = Red,
                                     StrokeThickness = 1.6, StrokeDashArray = new DoubleCollection { 2.5, 2 } };
                Root.Children.Add(old);
                return;

            case "addpoint":
                DrawTinPatch(Dim, null, 1.1);
                AddDot(new Point(12, 12), Green, 7.5);
                Ln(12, 9.2, 12, 14.8, White, 1.7);
                Ln(9.2, 12, 14.8, 12, White, 1.7);
                return;

            case "delpoint":
                DrawTinPatch(Dim, null, 1.1);
                AddDot(new Point(12, 12), Red, 7.5);
                Ln(9.9, 9.9, 14.1, 14.1, White, 1.7);
                Ln(14.1, 9.9, 9.9, 14.1, White, 1.7);
                return;

            case "movepoint":
                DrawTinPatch(Dim, null, 1.1);
                AddDot(new Point(6.5, 16), Gold, 4);
                var ghost = new Ellipse { Width = 7, Height = 7, Stroke = Dim, StrokeThickness = 1.2,
                                          StrokeDashArray = new DoubleCollection { 2, 1.6 } };
                Canvas.SetLeft(ghost, 14.5); Canvas.SetTop(ghost, 4.5);
                Root.Children.Add(ghost);
                P("M8.4,14.6 L15.8,9.4", null, Green, 1.7);
                P("M13.4,9.2 L16.4,8.8 L15.9,11.8", null, Green, 1.6);
                return;
        }
    }

    // ================= Survey: lines, curves, points, calcs =================
    // Survey teal is the family colour; gold marks the measured quantity being
    // specified (bearing, angle, distance) and green marks what gets created.

    private void DrawSurveyLine(string variant)
    {
        switch (variant)
        {
            case "bearing":
                // course with a north arrow and the bearing angle called out
                Ln(4.5, 19.5, 19, 8, Teal, 2.2);
                AddDot(new Point(4.5, 19.5), Gold, 3.4);
                Ln(4.5, 19.5, 4.5, 6, EdgeDeep, 1.3);
                P("M3.1,8.2 L4.5,5.4 L5.9,8.2", null, EdgeDeep, 1.3);
                P("M4.5,12.4 A7.5,7.5 0 0 1 10.2,15.6", null, Gold, 1.4);
                break;

            case "azimuth":
                // full circle from north
                Circ(12, 12.5, 7.6, null, EdgeDeep, 1.2);
                Ln(12, 12.5, 12, 4.9, EdgeDeep, 1.4);
                P("M10.7,7.1 L12,4.4 L13.3,7.1", null, EdgeDeep, 1.3);
                Ln(12, 12.5, 17.6, 17.2, Teal, 2.1);
                P("M12,6.9 A5.6,5.6 0 0 1 16.4,15.4", null, Gold, 1.4);
                AddDot(new Point(12, 12.5), Gold, 3);
                break;

            case "angle":
                // interior angle between two legs
                Ln(4, 19, 20, 19, Teal, 2.1);
                Ln(4, 19, 16.5, 6.5, Teal, 2.1);
                P("M11,19 A7,7 0 0 0 8.9,14.1", null, Gold, 1.5);
                AddDot(new Point(4, 19), Gold, 3.4);
                break;

            case "deflection":
                // continue ahead, then deflect
                Ln(3, 15.5, 12.5, 15.5, Teal, 2.1);
                var ext = new Line { X1 = 12.5, Y1 = 15.5, X2 = 20.5, Y2 = 15.5, Stroke = Dim,
                                     StrokeThickness = 1.3, StrokeDashArray = new DoubleCollection { 2.5, 2 } };
                Root.Children.Add(ext);
                Ln(12.5, 15.5, 19.5, 8, Teal, 2.1);
                P("M17.5,15.5 A5,5 0 0 0 16.1,12", null, Gold, 1.5);
                AddDot(new Point(12.5, 15.5), Gold, 3.2);
                break;

            case "tangent":
                // line running off tangent to a curve
                P("M3.5,18.5 A10,10 0 0 1 12.5,9.2", null, Teal, 2.1);
                Ln(12.5, 9.2, 21, 6.4, Gold, 2.1);
                AddDot(new Point(12.5, 9.2), Green, 3.6);
                break;

            case "stationoffset":
                // baseline with a station tick and a perpendicular offset
                Ln(3, 8, 21, 8, Teal, 2.1);
                for (int i = 0; i < 4; i++) Ln(5.5 + i * 4.4, 6.2, 5.5 + i * 4.4, 9.8, EdgeDeep, 1.2);
                Ln(14.3, 8, 14.3, 18.5, Gold, 1.9);
                AddDot(new Point(14.3, 18.5), Green, 3.8);
                break;

            case "bypoints":
                // a line drawn between two numbered points
                AddDot(new Point(5, 17.5), Gold, 4.6);
                AddDot(new Point(19, 7.5), Gold, 4.6);
                Ln(6.6, 16.4, 17.4, 8.6, Teal, 2.1);
                Circ(5, 17.5, 3.4, null, GoldDeep, 1);
                Circ(19, 7.5, 3.4, null, GoldDeep, 1);
                break;
        }
    }

    private void DrawSurveyCurve(string variant)
    {
        switch (variant)
        {
            case "fromend":
                // tangent line running into a curve at its end
                Ln(2.5, 18.5, 10, 18.5, Dim, 1.6);
                P("M10,18.5 A9,9 0 0 1 19.5,9", null, Teal, 2.3);
                AddDot(new Point(10, 18.5), Gold, 3.4);
                AddDot(new Point(19.5, 9), Green, 3.8);
                break;

            case "radius":
                // curve with its radius struck from the centre
                P("M4.5,17.5 A11,11 0 0 1 19,7", null, Teal, 2.3);
                Ln(6.5, 6.5, 19, 7, GoldDeep, 1.2);
                Ln(6.5, 6.5, 4.5, 17.5, GoldDeep, 1.2);
                AddDot(new Point(6.5, 6.5), Gold, 3.6);
                Txt("R", 9.6, 8.2, Gold, 7.5);
                break;

            case "vertical":
                // vertical curve joining two grades in profile
                Ln(2.5, 18.5, 8, 15, Dim, 1.5);
                Ln(16, 8.5, 21.5, 12.5, Dim, 1.5);
                P("M8,15 Q12,8.6 16,8.5", null, Teal, 2.3);
                AddDot(new Point(8, 15), Gold, 3.2);
                AddDot(new Point(16, 8.5), Gold, 3.2);
                AddDot(new Point(12.1, 10.9), Green, 3.4);
                break;
        }
    }

    private void DrawSurveyPoint(string variant)
    {
        switch (variant)
        {
            case "create":
                DrawPointMarker(12, 13, Teal, 6.5);
                AddDot(new Point(18.5, 6.5), Green, 8);
                Ln(18.5, 3.6, 18.5, 9.4, White, 1.6);
                Ln(15.6, 6.5, 21.4, 6.5, White, 1.6);
                break;

            case "import":
                // points arriving from a file
                AddFace(new[] { new Point(3, 3.5), new Point(11, 3.5), new Point(11, 13), new Point(3, 13) },
                        PaperFil, EdgeDeep, 1.4, false);
                for (int i = 0; i < 3; i++) Ln(4.8, 6 + i * 2.4, 9.2, 6 + i * 2.4, Dim, 1);
                P("M11.5,16.5 L18,16.5", null, Green, 1.9);
                P("M15.8,14.3 L18.4,16.5 L15.8,18.7", null, Green, 1.8);
                DrawPointMarker(19.5, 9, Teal, 4);
                break;

            case "export":
                DrawPointMarker(5.5, 9, Teal, 4);
                AddFace(new[] { new Point(14, 3.5), new Point(22, 3.5), new Point(22, 13), new Point(14, 13) },
                        PaperFil, EdgeDeep, 1.4, false);
                for (int i = 0; i < 3; i++) Ln(15.8, 6 + i * 2.4, 20.2, 6 + i * 2.4, Dim, 1);
                P("M5,16.5 L11.5,16.5", null, Gold, 1.9);
                P("M9.3,14.3 L11.9,16.5 L9.3,18.7", null, Gold, 1.8);
                break;

            case "groups":
                // three points bracketed together as a group
                DrawPointMarker(8, 7, Green, 3.6);
                DrawPointMarker(8, 13.5, Gold, 3.6);
                DrawPointMarker(8, 20, Teal, 3.6);
                P("M14,4.5 q3,0 3,3 v2.5 q0,2 2,2 q-2,0 -2,2 v2.5 q0,3 -3,3", null, Chevron, 1.5);
                break;

            case "edit":
                DrawPointMarker(9, 15, Teal, 5.5);
                // pencil over the marker
                P("M13,11 L18.5,5.5 L21,8 L15.5,13.5 Z", GoldFil, GoldDeep, 1.3);
                P("M13,11 L15.5,13.5 L12.2,14.3 Z", G("#E8E2D2", "#BFB7A4"), EdgeDeep, 1.1);
                break;
        }
    }

    /// <summary>The standard cross-in-circle point marker, used across the survey icons.</summary>
    private void DrawPointMarker(double cx, double cy, Brush accent, double r)
    {
        Ln(cx - r, cy, cx + r, cy, accent, 1.6);
        Ln(cx, cy - r, cx, cy + r, accent, 1.6);
        Circ(cx, cy, r * 0.72, null, accent, 1.4);
    }

    private void DrawSurveyCalc(string variant)
    {
        switch (variant)
        {
            case "closure":
                // traverse loop that doesn't quite close
                P("M5,18 L4,8 L13,4.5 L19.5,10.5 L14.5,18.2", null, Teal, 2);
                AddDot(new Point(5, 18), Gold, 3.2);
                AddDot(new Point(4, 8), Gold, 3.2);
                AddDot(new Point(13, 4.5), Gold, 3.2);
                AddDot(new Point(19.5, 10.5), Gold, 3.2);
                // the misclose, called out in red
                var gap = new Line { X1 = 14.5, Y1 = 18.2, X2 = 5, Y2 = 18, Stroke = Red,
                                     StrokeThickness = 1.6, StrokeDashArray = new DoubleCollection { 2, 1.6 } };
                Root.Children.Add(gap);
                break;

            case "parcel":
                DrawLot(TealFil, Teal, 1.8);
                Txt("Σ", 9.4, 8.2, Gold, 10);
                break;

            case "traverse":
                // occupied stations with sight lines
                P("M4,19 L9,7.5 L17,11 L20.5,5", null, Teal, 2);
                foreach (var p in new[] { new Point(4, 19), new Point(9, 7.5), new Point(17, 11), new Point(20.5, 5) })
                {
                    AddDot(p, Gold, 4);
                    Circ(p.X, p.Y, 2.9, null, GoldDeep, 1);
                }
                break;

            case "inverse":
                // distance and bearing back between two points
                AddDot(new Point(5, 17.5), Gold, 4.2);
                AddDot(new Point(19, 8), Gold, 4.2);
                Ln(5, 17.5, 19, 8, Teal, 2);
                P("M8.6,12.4 L6.2,14 L8.9,15.3", null, Green, 1.4);
                P("M15.4,13.1 L17.8,11.5 L15.1,10.2", null, Green, 1.4);
                break;
        }
    }

    private void DrawSurveyLabel(string variant)
    {
        switch (variant)
        {
            case "creator":
                // leader from a point to a text block
                DrawPointMarker(5.5, 17.5, Teal, 4);
                Ln(8, 15.5, 12.5, 10, Gold, 1.4);
                AddFace(new[] { new Point(12, 4), new Point(21.5, 4), new Point(21.5, 11), new Point(12, 11) },
                        PaperFil, EdgeDeep, 1.3, false);
                Ln(13.5, 6.3, 20, 6.3, Dim, 1.1);
                Ln(13.5, 8.7, 18, 8.7, Dim, 1.1);
                break;

            case "separation":
                // moving the label away from its point
                DrawPointMarker(6, 16, Teal, 4);
                AddFace(new[] { new Point(13, 5), new Point(21.5, 5), new Point(21.5, 11), new Point(13, 11) },
                        PaperFil, EdgeDeep, 1.3, false);
                var lead = new Line { X1 = 8.5, Y1 = 14, X2 = 13, Y2 = 10.5, Stroke = Gold,
                                      StrokeThickness = 1.4, StrokeDashArray = new DoubleCollection { 2.5, 2 } };
                Root.Children.Add(lead);
                P("M11.2,10.6 L13.4,10.2 L12.6,12.3", null, Gold, 1.3);
                break;

            case "shrinkgrow":
                // one label at two sizes
                Txt("A", 3.2, 8.4, Teal, 15);
                Txt("A", 15.5, 12.6, Teal, 9);
                P("M12.5,5.5 L20.5,5.5", null, Gold, 1.5);
                P("M18.4,3.6 L20.8,5.5 L18.4,7.4", null, Gold, 1.4);
                break;
        }
    }

    private void DrawEasement(string variant)
    {
        switch (variant)
        {
            case "delineate":
                // a strip easement crossing a lot
                DrawLot(null, Dim, 1.5, false);
                AddFace(new[] { new Point(4.6, 10.4), new Point(18.4, 7.6),
                                new Point(19.6, 13.2), new Point(5.9, 16.1) },
                        F("#553FC5B7"), Teal, 1.7, true);
                break;

            case "table":
                AddFace(new[] { new Point(3, 5), new Point(21, 5), new Point(21, 19), new Point(3, 19) },
                        PaperFil, EdgeDeep, 1.5, false);
                P("M3,9 H21", null, Gold, 1.6);
                Ln(11, 5, 11, 19, EdgeDeep, 1);
                Ln(3, 13, 21, 13, EdgeDeep, 1);
                Ln(3, 16, 21, 16, EdgeDeep, 1);
                break;
        }
    }

    // ================= Parcels & Boundary =================
    // A parcel reads as a closed lot outline; boundary work reads as monuments,
    // deed calls and closure. Survey teal is the family colour, with gold for
    // measured/record callouts and green for anything that creates.

    /// <summary>Small text label positioned by its top-left corner.</summary>
    private void Txt(string text, double x, double y, Brush fill, double size, bool bold = true)
    {
        var t = new TextBlock
        {
            Text = text,
            FontSize = size,
            Foreground = fill,
            FontWeight = bold ? FontWeights.Bold : FontWeights.Normal,
        };
        Canvas.SetLeft(t, x); Canvas.SetTop(t, y);
        Root.Children.Add(t);
    }

    /// <summary>The lot outline every parcel icon is built on.</summary>
    private static Point[] LotShape => new[]
    {
        new Point(3.5, 7), new Point(15.5, 4.5), new Point(20.5, 15), new Point(7, 19.5)
    };

    private void DrawLot(Brush? fill, Brush stroke, double th = 1.9, bool dash = false)
        => AddFace(LotShape, fill, stroke, th, dash);

    private void DrawParcel(string variant)
    {
        switch (variant)
        {
            case "create":
                DrawLot(TealFil, Teal);
                // green "new" node on the corner being placed
                AddDot(new Point(20.5, 15), Green, 5.4);
                Ln(20.5, 12.9, 20.5, 17.1, White, 1.5);
                Ln(18.4, 15, 22.6, 15, White, 1.5);
                break;

            case "layout":
                // lot with a swing line pivoting to hit a target area
                DrawLot(null, Teal);
                Ln(3.5, 7, 18, 17.2, Gold, 1.7);
                P("M14.5,9.5 A7,7 0 0 1 18.6,15.6", null, GoldDeep, 1.3);
                AddDot(new Point(3.5, 7), Gold, 3.4);
                break;

            case "subdivide":
                // one lot cut into three
                DrawLot(TealFil, Teal, 1.9);
                Ln(9.2, 5.8, 12.6, 18.3, Gold, 1.6);
                Ln(14.9, 4.6, 17.5, 16.7, Gold, 1.6);
                break;

            case "merge":
                // two lots becoming one — shared line dissolving
                DrawLot(TealFil, Teal);
                Ln(11.8, 5.7, 15.4, 18.1, Green, 1.6);
                P("M8.5,12 L11,12 M16.2,12 L18.7,12", null, Green, 1.7);
                P("M10.4,10.4 L12.2,12 L10.4,13.6", null, Green, 1.5);
                P("M16.8,10.4 L15,12 L16.8,13.6", null, Green, 1.5);
                break;

            case "split":
                // cut line straight through the lot
                DrawLot(TealFil, Teal);
                Ln(1.8, 15.5, 22.2, 8.5, Red, 1.9);
                AddDot(new Point(1.8, 15.5), Red, 3);
                AddDot(new Point(22.2, 8.5), Red, 3);
                break;

            case "renumber":
                DrawLot(null, Teal);
                Txt("12", 8.2, 8.4, Gold, 9);
                Ln(8.4, 17.4, 15.6, 17.4, GoldDeep, 1.3);
                break;

            case "table":
                // parcel table: header row plus data rows
                AddFace(new[] { new Point(3, 5), new Point(21, 5), new Point(21, 19), new Point(3, 19) },
                        PaperFil, EdgeDeep, 1.5, false);
                P("M3,9 H21", null, Teal, 1.6);
                Ln(9.5, 5, 9.5, 19, EdgeDeep, 1);
                Ln(3, 13, 21, 13, EdgeDeep, 1);
                Ln(3, 16, 21, 16, EdgeDeep, 1);
                break;

            case "area":
                DrawLot(TealFil, Teal);
                Txt("SF", 8.6, 9.2, GoldDeep, 8);
                break;
        }
    }

    private void DrawBoundary(string variant)
    {
        switch (variant)
        {
            case "deedcall":
                // bearing / distance callout on a single course
                Ln(4, 18, 19, 8, Teal, 2.1);
                AddDot(new Point(4, 18), Gold, 3.2);
                AddDot(new Point(19, 8), Gold, 3.2);
                Txt("N45E", 5.2, 3.4, Gold, 7);
                P("M6.5,14.8 L16.5,8.2", null, GoldDeep, 1);
                break;

            case "fromlines":
                // loose lines closing into a boundary
                DrawLot(null, Dim, 1.5, true);
                P("M3.5,7 L15.5,4.5 L20.5,15", null, Teal, 2.1);
                AddDot(new Point(3.5, 7), Green, 3.2);
                AddDot(new Point(20.5, 15), Green, 3.2);
                break;

            case "adjoiner":
                // two parcels sharing a common line
                AddFace(new[] { new Point(2.5, 6.5), new Point(11.5, 5), new Point(12.8, 18), new Point(4, 19.5) },
                        TealFil, Teal, 1.7, false);
                AddFace(new[] { new Point(11.5, 5), new Point(20.5, 6.8), new Point(21.5, 17), new Point(12.8, 18) },
                        null, Dim, 1.6, true);
                Ln(11.5, 5, 12.8, 18, Gold, 2);
                break;

            case "setmonument":
                DrawMonument(Green, true);
                break;

            case "foundmonument":
                DrawMonument(Gold, false);
                break;

            case "close":
                // closed traverse loop with the closure error called out
                DrawLot(null, Teal, 2.0);
                foreach (var p in LotShape) AddDot(p, Gold, 3);
                P("M14.6,19.8 A8,8 0 0 0 19.4,16.6", null, Green, 1.5);
                P("M17.6,15.6 L19.8,16.8 L18.9,19", null, Green, 1.5);
                break;

            case "recordmeasured":
                // record course vs measured course
                Ln(3.5, 16.5, 20.5, 9.5, Gold, 1.9);
                var rec = new Line { X1 = 3.5, Y1 = 19, X2 = 20.5, Y2 = 12, Stroke = Teal,
                                     StrokeThickness = 1.9, StrokeDashArray = new DoubleCollection { 3, 2 } };
                Root.Children.Add(rec);
                Txt("M", 2.2, 6.6, Gold, 7.5);
                Txt("R", 2.2, 12.4, Teal, 7.5);
                break;

            case "legal":
                // deed document with a seal
                AddFace(new[] { new Point(5, 3.5), new Point(18, 3.5), new Point(18, 20.5), new Point(5, 20.5) },
                        PaperFil, EdgeDeep, 1.5, false);
                for (int i = 0; i < 4; i++) Ln(7.5, 7.5 + i * 2.6, 15.5, 7.5 + i * 2.6, Dim, 1.1);
                Circ(16.5, 17.5, 3.6, RedFil, Red, 1.3);
                Circ(16.5, 17.5, 1.8, null, White, 0.9);
                break;
        }
    }

    /// <summary>Survey monument: cap over a rebar, with hubs/ticks for a set point.</summary>
    private void DrawMonument(Brush accent, bool set)
    {
        // rebar shaft
        Ln(12, 10.5, 12, 21, EdgeDeep, 2.2);
        // cap
        Circ(12, 8.5, 4.6, set ? GreenFil : GoldFil, accent, 1.6);
        Ln(12, 5.6, 12, 11.4, White, 1.2);
        Ln(9.1, 8.5, 14.9, 8.5, White, 1.2);
        if (set)
        {
            // "just driven" ticks
            Ln(5.5, 15, 8.5, 13.5, accent, 1.4);
            Ln(18.5, 15, 15.5, 13.5, accent, 1.4);
        }
        else
        {
            // found: witness circle
            var w = new Ellipse { Width = 17, Height = 17, Stroke = accent, StrokeThickness = 1.1,
                                  StrokeDashArray = new DoubleCollection { 2, 2 } };
            Canvas.SetLeft(w, 3.5); Canvas.SetTop(w, 5);
            Root.Children.Add(w);
        }
    }

    // ================= hydrology, drainage details, and the two pipe modules' odds and ends =================
    // One family, drawn to one set of conventions: the ground is a thin grey line with grass ticks,
    // water is ice blue, a pipe or main is accent blue, the figure the command exists to produce is
    // gold, and anything that has gone wrong is coral. A dashed line is always "what it was" or
    // "what is assumed" against a solid "what it is".

    /// <summary>A dashed polyline, which several of these use for "where it was" or "what is assumed".</summary>
    private void Dash(Brush stroke, double th, params Point[] pts)
    {
        var p = new Polyline
        {
            Stroke = stroke, StrokeThickness = th,
            StrokeDashArray = new DoubleCollection { 2.2, 1.7 },
            Points = new PointCollection(pts),
        };
        Root.Children.Add(p);
    }

    /// <summary>A small clock face, for the two icons that are about time.</summary>
    private void Clock(double cx, double cy, double r)
    {
        Circ(cx, cy, r, GoldFil, GoldDeep, 1.3);
        Ln(cx, cy, cx, cy - r * 0.62, F("#FF20242B"), 1.4);
        Ln(cx, cy, cx + r * 0.52, cy + r * 0.36, F("#FF20242B"), 1.4);
    }

    /// <summary>TC — the path the water takes, and the clock that times it.</summary>
    private void DrawTimeOfConcentration()
    {
        // Three legs, each steeper than the last and each a different thing: sheet flow over the
        // flat, then a swale, then a channel. Drawn in three colours rather than as one bent line,
        // because the whole point of the command is that they are not the same leg.
        P("M2.2,9.6 L8.4,10.6", null, Green, 2.6);
        P("M8.4,10.6 L14.4,14.6", null, Teal, 2.6);
        P("M14.4,14.6 L21.4,21.0", null, Accent, 2.6);

        // A node at each change, so the three read as a chain.
        Circ(8.4, 10.6, 1.25, GoldFil, GoldDeep, 0.9);
        Circ(14.4, 14.6, 1.25, GoldFil, GoldDeep, 0.9);

        // Grass over the sheet flow leg, which is what makes it the slow one. Standing clear of
        // the leg rather than on it: a tick drawn off a 2.6 stroke merges into it and the pair
        // reads as one caterpillar.
        Ln(3.4, 8.0, 3.0, 5.9, Green, 1.0);
        Ln(5.2, 8.3, 4.8, 6.2, Green, 1.0);
        Ln(7.0, 8.6, 6.6, 6.5, Green, 1.0);

        Clock(18.0, 5.6, 3.9);
    }

    /// <summary>RAINCURVE — intensity against duration, with the rain it is a curve of.</summary>
    private void DrawRainCurve()
    {
        Ln(4.6, 4.2, 4.6, 19.6, Edge, 1.3);
        Ln(4.6, 19.6, 21.4, 19.6, Edge, 1.3);

        // Falling away: the longer the storm, the gentler it rains.
        P("M6,7.4 C9.6,8 11.4,13.4 20.6,17.6", null, Gold, 2.3);

        // The drops, slanting as rain is always drawn.
        Ln(9.0, 3.0, 8.2, 5.4, Ice, 1.4);
        Ln(13.0, 2.6, 12.2, 5.0, Ice, 1.4);
        Ln(17.0, 3.2, 16.2, 5.6, Ice, 1.4);
    }

    /// <summary>HYDROGRAPH — the storm in blocks above, the flow it produces below.</summary>
    private void DrawHydrograph()
    {
        // The design storm, heaviest in the middle, hanging from the top the way a hyetograph is
        // drawn. The middle block is the whole reason the alternating block method arranges it so.
        // Hung from a line across the top, which is what makes them read as rain falling rather
        // than as a row of floating ticks.
        Ln(3.0, 2.6, 21.0, 2.6, Edge, 1.2);

        Rect(4.6, 2.6, 2.8, 3.2, IceFil, Ice, 1.0);
        Rect(8.0, 2.6, 2.8, 5.4, IceFil, Ice, 1.0);
        Rect(11.4, 2.6, 2.8, 7.4, IceFil, Ice, 1.0);
        Rect(14.8, 2.6, 2.8, 4.4, IceFil, Ice, 1.0);
        Rect(18.2, 2.6, 2.8, 2.4, IceFil, Ice, 1.0);

        Ln(3.0, 20.0, 21.2, 20.0, Edge, 1.2);

        // Up, over, and a long way back down, which is the shape a peak cannot tell you.
        P("M3.4,19.8 C8,19.2 10.4,12.6 12.6,12.6 C15.6,12.6 17.2,18.6 21.0,19.8",
          null, Accent, 2.4);
    }

    /// <summary>BASINOUTLET — the basin in section with the low-flow hole and the overflow.</summary>
    private void DrawBasinOutlet()
    {
        P("M2.4,8.4 L7.0,19.2 L17.0,19.2 L21.6,8.4", null, EdgeDeep, 1.6);
        P("M5.0,14.6 L7.9,19.2 L16.1,19.2 L19.0,14.6 Z", IceFil, null, 0);

        // The riser: a hole near the bottom for the design release, a crest over the top for the
        // storm past the design one.
        Rect(10.6, 9.2, 2.8, 10.0, AccentFil, AccentDeep, 1.2);
        Ln(9.6, 9.8, 14.4, 9.8, Gold, 2.0);

        // The low-flow hole, on the face of the riser rather than buried in it, with the dribble
        // it lets go. It is the outlet the pond is actually sized by.
        Circ(10.6, 16.4, 1.3, GoldFil, GoldDeep, 1.1);
        Ln(9.0, 16.4, 7.4, 16.4, Gold, 1.5);
    }

    /// <summary>BASINROUTE — a peak in, the same water out, spread.</summary>
    private void DrawBasinRoute()
    {
        P("M2.4,10.2 L6.6,19.4 L17.4,19.4 L21.6,10.2", null, EdgeDeep, 1.5);
        P("M4.8,15.2 L7.6,19.4 L16.4,19.4 L19.2,15.2 Z", IceFil, null, 0);

        // Sharp in.
        P("M2.6,8.0 L5.0,2.8 L7.4,8.0", null, Red, 2.0);

        // Flat out, through the hole in the bank.
        P("M15.2,8.0 C17.2,5.6 19.4,5.6 21.4,8.0", null, Green, 2.0);
        Circ(18.6, 16.8, 1.1, GoldFil, GoldDeep, 1.0);
    }

    /// <summary>INLETSPACING — the spread cut back at each inlet, and the spacing measured.</summary>
    private void DrawInletSpacing()
    {
        Ln(2.4, 8.6, 21.6, 8.6, EdgeDeep, 1.6);

        // The water widening down the gutter and cut back at every inlet: the sawtooth is the whole
        // method, and the limit it is cut back from is the spread.
        P("M2.6,9.0 L8.0,13.2 L8.0,9.0 L14.0,12.8 L14.0,9.0 L19.8,12.6 L19.8,9.0",
          IceFil, Ice, 1.0);

        Rect(7.2, 6.9, 1.8, 2.9, GoldFil, GoldDeep, 1.0);
        Rect(13.2, 6.9, 1.8, 2.9, GoldFil, GoldDeep, 1.0);
        Rect(19.0, 6.9, 1.8, 2.9, GoldFil, GoldDeep, 1.0);

        // And the figure that comes back: how far apart they go. Witness lines well clear of the
        // dimension, and arrowheads on it, or a short bar with blobs on the ends reads as a
        // dumbbell and not as a measurement.
        Ln(8.0, 14.2, 8.0, 20.6, Teal, 0.9);
        Ln(14.0, 14.0, 14.0, 20.6, Teal, 0.9);
        Ln(8.0, 19.4, 14.0, 19.4, Teal, 1.0);
        P("M9.4,18.6 L8.1,19.4 L9.4,20.2", null, Teal, 1.0);
        P("M12.6,18.6 L13.9,19.4 L12.6,20.2", null, Teal, 1.0);
    }

    /// <summary>INLETBYPASS — what goes in, and what runs past to the next one.</summary>
    private void DrawInletBypass()
    {
        Ln(2.4, 9.0, 21.6, 9.0, EdgeDeep, 1.6);

        Rect(6.4, 7.3, 3.4, 3.3, GoldFil, GoldDeep, 1.1);

        // Down the one it reaches.
        Ln(8.1, 11.2, 8.1, 14.6, Accent, 2.1);
        P("M6.7,13.2 L8.1,15.0 L9.5,13.2", null, Accent, 2.1);

        // Past it, down the gutter, to the next.
        P("M10.4,10.4 C13.4,11.6 15.4,11.6 18.2,10.4", null, Ice, 2.1);
        P("M16.8,9.4 L18.8,10.4 L16.8,11.4", null, Ice, 1.8);

        Rect(18.4, 7.3, 2.6, 3.3, null, EdgeDeep, 1.1);
    }

    /// <summary>DROPMANHOLE — a run arriving high, taken down outside the wall.</summary>
    private void DrawDropManhole()
    {
        Rect(8.6, 5.4, 7.2, 14.4, Glass, EdgeDeep, 1.4);
        Ln(8.0, 5.4, 16.4, 5.4, Edge, 1.7);

        // Arriving high, into a tee.
        Ln(2.2, 8.2, 6.6, 8.2, Accent, 2.4);
        Circ(6.6, 8.2, 1.2, GoldFil, GoldDeep, 1.0);

        // Down the outside of the wall and in at the bench, which is the detail.
        P("M6.6,9.4 L6.6,17.2 L8.6,17.2", null, Accent, 2.2);

        // And away.
        Ln(15.8, 17.2, 21.8, 17.2, Accent, 2.4);
    }

    /// <summary>SEWERREGRADE — where it was, where it is going, and the move between.</summary>
    private void DrawSewerRegrade()
    {
        P("M2.4,5.0 L8,4.2 L15,5.6 L21.6,5.0", null, F("#889AA7B6"), 1.2);

        // Where it was. Long dashes on a thin stroke: at 2.2 thick with a 2.2 dash this read as
        // a row of gold dots and not as a line at all.
        var was = new Polyline
        {
            Stroke = Gold, StrokeThickness = 1.6,
            StrokeDashArray = new DoubleCollection { 4.2, 2.6 },
            Points = new PointCollection
            {
                new Point(3.4, 10.4), new Point(11, 12.4), new Point(20, 14.8),
            },
        };
        Root.Children.Add(was);

        // And where it is going.
        P("M3.4,15.4 L11,17.4 L20,19.8", null, Accent, 2.8);

        // Taken down, which is the direction it nearly always goes.
        P("M6.8,11.4 L6.8,15.2", null, Green, 1.3);
        P("M5.6,13.8 L6.8,15.4 L8.0,13.8", null, Green, 1.3);
        P("M16.0,13.9 L16.0,17.7", null, Green, 1.3);
        P("M14.8,16.3 L16.0,17.9 L17.2,16.3", null, Green, 1.3);
    }

    /// <summary>SULPHIDE — the gas off the surface, and the crown it eats.</summary>
    private void DrawSulphide()
    {
        Circ(12, 13, 8.0, null, EdgeDeep, 1.5);

        // Part full: the surface the gas comes off, and the wetted wall it is made on.
        P("M4.4,15.4 A8.0,8.0 0 1 0 19.6,15.4 Z", IceFil, null, 0);

        // The crown going from the inside while the invert looks perfect: a bitten arc rather
        // than a mark, because that is what it is.
        P("M5.2,9.8 A8.0,8.0 0 0 1 18.8,9.8", null, Red, 2.8);
        P("M6.6,8.2 L8.0,10.2 L9.6,8.0 L11.2,10.2 L12.8,8.0 L14.4,10.2 L15.8,8.4",
          null, RedFil, 1.3);

        // And what does it: the gas off the surface.
        P("M9.6,14.6 C9.0,13.0 10.4,12.2 9.8,10.6", null, Gold, 1.5);
        P("M14.2,14.4 C13.6,12.8 15.0,12.0 14.4,10.4", null, Gold, 1.5);
    }

    /// <summary>WETWELL — the well, the pump in the bottom, and the main rising out.</summary>
    private void DrawWetWell()
    {
        Rect(4.6, 6.6, 9.0, 13.4, Glass, EdgeDeep, 1.5);
        Rect(5.4, 12.6, 7.4, 6.6, IceFil, Ice, 0);
        Ln(5.0, 6.6, 13.2, 6.6, Edge, 1.7);

        // The gravity system handing over.
        Ln(1.6, 9.4, 4.6, 9.4, Accent, 2.4);

        // The pump, drawn big enough to be seen under the main it feeds, with the impeller on it.
        Circ(9.2, 16.6, 2.9, VioletFil, Violet, 1.2);
        Ln(7.4, 16.6, 11.0, 16.6, White, 1.1);
        Ln(9.2, 14.8, 9.2, 18.4, White, 1.1);

        P("M9.2,13.7 L9.2,4.2 L20.4,4.2", null, Red, 2.4);
        P("M18.9,3.0 L21.2,4.2 L18.9,5.4", null, Red, 1.9);
    }

    /// <summary>PUMPSTATION — the station read as part of the network: the three figures asked of it.</summary>
    private void DrawPumpStation()
    {
        Rect(2.8, 8.6, 6.8, 11.4, Glass, EdgeDeep, 1.4);
        Rect(3.5, 13.8, 5.4, 5.5, IceFil, Ice, 0);
        Ln(3.2, 8.6, 9.2, 8.6, Edge, 1.5);

        P("M6.2,13.8 L6.2,5.4 L12.0,5.4", null, Red, 2.3);

        // The pump curve, which is what reading a station actually produces: head falling away as
        // the flow rises, with the duty point on it. A clock here would say "time", which is the
        // time-of-concentration icon's job and nothing to do with this.
        Rect(11.8, 8.6, 9.6, 10.6, Glass, EdgeDeep, 1.2);
        P("M13.0,10.6 C15.4,11.0 17.6,14.6 20.2,17.4", null, Gold, 2.0);
        Circ(16.8, 13.4, 1.4, GoldFil, GoldDeep, 1.1);
    }

    /// <summary>LOOPSOLVE — a loop fed one end and drawn the other, splitting both ways round.</summary>
    private void DrawLoopSolve()
    {
        P("M12,3.4 L20.6,12 L12,20.6 L3.4,12 Z", null, Accent, 2.3);

        Circ(12, 3.4, 1.7, GreenFil, Green, 1.1);
        Circ(12, 20.6, 1.7, RedFil, Red, 1.1);

        // Both ways round, which is the thing a tree cannot say.
        P("M14.9,7.0 L16.8,8.3 L15.2,9.4", null, Gold, 1.7);
        P("M9.1,7.0 L7.2,8.3 L8.8,9.4", null, Gold, 1.7);
    }

    /// <summary>PRV — a head held high one side of a valve and lower the other.</summary>
    private void DrawPressureZone()
    {
        Ln(2.4, 15.8, 21.6, 15.8, Accent, 2.4);

        // The bowtie, which is what a reducing valve is drawn as.
        P("M9.2,13.6 L9.2,18.0 L12.0,15.8 Z", GoldFil, GoldDeep, 1.1);
        P("M12.0,15.8 L14.8,13.6 L14.8,18.0 Z", GoldFil, GoldDeep, 1.1);

        // What it holds: a long way up on the high side, a good deal less on the low one. Solid
        // rather than dashed, because the two have to be compared at a glance and a dashed line
        // at this size is a grey smear.
        Ln(2.4, 4.2, 9.0, 4.2, Ice, 2.0);
        Ln(15.0, 9.6, 21.6, 9.6, Ice, 2.0);

        // The columns of water under each, which is what a head is.
        Rect(3.4, 4.2, 4.6, 11.4, F("#334FA8E8"), Ice, 0);
        Rect(16.0, 9.6, 4.6, 6.0, F("#334FA8E8"), Ice, 0);

        Ln(2.4, 4.2, 2.4, 15.7, Teal, 1.2);
        Ln(21.6, 9.6, 21.6, 15.7, Teal, 1.2);
    }

    /// <summary>BUILDING — a footprint, which is the thing the fire code measures to.</summary>
    private void DrawBuilding()
    {
        // An L, which is what reads as a building footprint on a plan: a rectangle reads as a
        // rectangle, and with a hip roof drawn on it, as a cushion.
        P("M3.4,5.2 L14.2,5.2 L14.2,11.4 L20.6,11.4 L20.6,19.4 L3.4,19.4 Z",
          G("#55707B8A", "#2E505A66"), EdgeDeep, 1.5);

        // A door on the long face, which settles which way round it is.
        Rect(8.0, 17.4, 3.0, 2.0, AccentFil, AccentDeep, 1.0);

        // And a light well, so the inside is not a blank.
        Rect(5.6, 8.0, 3.4, 3.4, null, Edge, 1.0);
    }

    /// <summary>HOSELAY — the long way round to the far corner, along the lane.</summary>
    private void DrawHoseLay()
    {
        P("M3.8,3.8 L14.6,3.8 L14.6,12.6 L3.8,12.6 Z",
          G("#55707B8A", "#2E505A66"), EdgeDeep, 1.3);

        // The lane, which is what the code measures along.
        Ln(2.2, 19.6, 21.8, 19.6, Edge, 2.8);

        // The hydrant on it.
        Circ(5.0, 19.6, 1.9, RedFil, Red, 1.2);

        // And the hose: down the lane, up the side, back to the corner furthest from it.
        Dash(Gold, 2.0, new Point(5.0, 19.6), new Point(18.8, 19.6),
             new Point(18.8, 3.8), new Point(14.6, 3.8));

        Circ(14.6, 3.8, 1.6, null, Gold, 1.5);
    }


    /// <summary>
    /// CHANNEL — the section of a ditch, seen end on.
    ///
    /// End on and not in plan, because the section is what the command asks for and a ditch in
    /// plan is two parallel lines, which is also what a road is. One dimension: the depth to top
    /// of bank. A second across the floor was drawn first and read as a dumbbell, and a
    /// side-slope tick drawn after that hung outside the cut and read as a stray bracket. The
    /// trapezoid says the banks are laid back without anything having to point at them.
    /// </summary>
    private void DrawChannelIcon()
    {
        var ground = F("#8A949F");

        // Ground across the whole width, so the cut is a hole in something rather than a shape.
        Ln(0.8, 7.8, 6.4, 7.8, ground, 1.6);
        Ln(17.6, 7.8, 23.2, 7.8, ground, 1.6);

        // Grass. Thin, because a 1.1 tick off a 1.6 line reads as grass and a 1.6 tick merges
        // with the line into one caterpillar.
        foreach (double x in new[] { 2.2, 3.8, 5.4, 18.6, 20.2, 21.8 })
            Ln(x, 7.8, x - 0.6, 5.8, Green, 1.1);

        // The cut: 3:1 banks to a flat bottom.
        P("M6.4,7.8 L9.9,17.4 L14.1,17.4 L17.6,7.8 Z", EarthFil, F("#7C5B2E"), 1.4);

        // The depth, down the middle. Thin bar, short ticks.
        Ln(12.0, 8.6, 12.0, 16.6, GoldDeep, 1.2);
        Ln(11.1, 8.6, 12.9, 8.6, GoldDeep, 0.9);
        Ln(11.1, 16.6, 12.9, 16.6, GoldDeep, 0.9);
    }

    /// <summary>
    /// CHANNELFLOW — the same section with water in it, and how deep it runs.
    ///
    /// The answer is a depth, so the water is the brightest thing in it and the depth is the gold
    /// dimension — gold being what the family uses for the figure a command exists to produce.
    /// The first version dimensioned the freeboard in gold and the depth in blue, which put two
    /// bars in a line down the middle and made one pole of them, and had the subordinate figure
    /// in the colour that means "this is the answer".
    ///
    /// The surface is a straight line and not a wavy one: a wave would say supercritical, which
    /// is a different finding and one this icon must not make for itself.
    /// </summary>
    private void DrawChannelFlow()
    {
        var ground = F("#8A949F");

        Ln(0.8, 7.8, 6.4, 7.8, ground, 1.6);
        Ln(17.6, 7.8, 23.2, 7.8, ground, 1.6);

        // The water first, so the bank outline is drawn over its edges and contains it. The
        // surface stops at the banks: a line that ran past them would be a ditch leaking.
        P("M8.0,12.6 L9.9,17.4 L14.1,17.4 L16.0,12.6 Z", IceFil, null, 0);
        Ln(8.0, 12.6, 16.0, 12.6, Ice, 1.8);

        // The cut, outline only.
        P("M6.4,7.8 L9.9,17.4 L14.1,17.4 L17.6,7.8 Z", null, F("#7C5B2E"), 1.4);

        // The depth of water, which is the answer.
        Ln(12.0, 13.2, 12.0, 16.6, GoldDeep, 1.3);
        Ln(11.1, 13.2, 12.9, 13.2, GoldDeep, 0.9);
        Ln(11.1, 16.6, 12.9, 16.6, GoldDeep, 0.9);
    }

    /// <summary>
    /// CHANNELPROFILE — the water surface down a reach, which is not parallel to the bed.
    ///
    /// The only long section in the channel family. CHANNEL and CHANNELFLOW are both
    /// cross-sections, and a third cross-section would have been a third ditch seen end on with
    /// some small difference inside it that nobody reads at twenty-six pixels. Turning the view
    /// ninety degrees says what this command is in the shape of the thing.
    ///
    /// **The whole idea is one gap.** The pale line is normal depth: parallel to the bed, which is
    /// what parallel means — uniform flow. The gold line is the water surface, and it comes away
    /// from the pale one toward the control at the right, flattening as it goes, which is what a
    /// backwater curve does. At the left the two are together, because that is where the profile
    /// has come back to normal depth. Gold is on the curve rather than the bed because the curve
    /// is what the command exists to produce.
    ///
    /// The surface is drawn flattening and not rising: an M1 curve's water surface tends toward
    /// horizontal as the pool gets deeper, while the bed goes on falling, and drawing it rising
    /// in screen terms would have said the water runs uphill.
    /// </summary>
    private void DrawChannelProfile()
    {
        // The ground over the cut, faint, the way the other long sections do it.
        P("M2.2,7.4 L8,6.4 L15,8.2 L21.8,7.2", null, F("#889AA7B6"), 1.2);

        // The water, filled between the bed and the surface. Drawn first so the bed and the
        // surface are both lines over it rather than edges of it.
        P("M2.2,12.2 C9,12.5 15,13.2 21.8,13.9 L21.8,19.4 L2.2,15.4 Z", IceFil, null, 0);

        // Normal depth: parallel to the bed, because that is what uniform flow is. Thin and pale,
        // so it reads as the datum the gold line departs from rather than as a second answer.
        Ln(2.2, 12.2, 21.8, 16.2, F("#9A7FC4FF"), 1.0);

        // The bed, falling to the right.
        Ln(2.2, 15.4, 21.8, 19.4, F("#7C5B2E"), 1.6);

        // And the water surface, which is the answer.
        P("M2.2,12.2 C9,12.5 15,13.2 21.8,13.9", null, Gold, 1.8);

        // The control at the foot: the depth that holds the whole curve up.
        Ln(21.8, 13.9, 21.8, 19.4, GoldDeep, 1.3);
    }

    /// <summary>
    /// CULVERTCHECK — the water standing in front of a culvert, against the road over it.
    ///
    /// A long section, because the whole answer is a height: the pool held up on the upstream
    /// face, the barrel through the fill, the road over it, and the gold dimension from the
    /// barrel invert to the water surface.
    ///
    /// Three times redrawn. The barrel was two sloping lines, which read as straps round a
    /// parcel; then one line four pixels thick, which read as a sausage lying underneath. The
    /// third fault was not the stroke but the composition — the embankment took the whole canvas,
    /// so the water, which is what the command actually measures, came out as a sliver with its
    /// dimension floating off the left edge. The fill is a third narrower and set right, and the
    /// pool has the room it needs to look like a pool.
    ///
    /// The upstream face runs from the toe at (5.6, 20.2) to the shoulder at (10.2, 8.0), so a
    /// surface standing at 11.0 meets it at x = 9.11. The wedge is drawn to that point rather
    /// than to a guess, which is the difference between water against a bank and water through
    /// one.
    /// </summary>
    private void DrawCulvertCheck()
    {
        var ground = F("#8A949F");

        // The ground the pool stands on, out to the left.
        Ln(0.6, 20.2, 6.0, 20.2, ground, 1.4);

        // The embankment, and the road along the top of it rather than floating over it.
        P("M5.6,20.2 L10.2,8.0 L17.8,8.0 L22.4,20.2 Z", EarthFil, F("#7C5B2E"), 1.2);
        Ln(9.6, 7.4, 18.4, 7.4, F("#4A5560"), 2.4);

        // The pool, against the face.
        P("M0.6,11.0 L9.11,11.0 L5.6,20.2 L0.6,20.2 Z", IceFil, null, 0);
        Ln(0.6, 11.0, 9.4, 11.0, Ice, 1.8);

        // The barrel: a wall, then a bore inside it. It starts in the pool and comes out the far
        // toe, which is what going through a fill looks like.
        Ln(3.4, 17.2, 23.2, 18.0, F("#1F4E8C"), 3.0);
        Ln(3.4, 17.2, 23.2, 18.0, AccentFil, 1.6);

        // The headwater: barrel invert up to the surface.
        Ln(2.2, 11.6, 2.2, 17.0, GoldDeep, 1.3);
        Ln(1.3, 11.6, 3.1, 11.6, GoldDeep, 0.9);
        Ln(1.3, 17.0, 3.1, 17.0, GoldDeep, 0.9);

        // And how near the road it came, which is what the headwater is asked about.
        Dash(Red, 1.5, new Point(9.9, 11.0), new Point(9.9, 7.4));
    }

    /// <summary>
    /// BASIN — the pond as an object in the drawing, with a name on it.
    ///
    /// The point of the command is that a pond is a thing on the plan rather than a calculation
    /// on the screen, so it is drawn in plan with a tag. The rings are the stages the
    /// stage-storage table was measured at; the accent box on the bank is the outlet structure.
    ///
    /// The pipe out of the outlet is gone. A ring with a straight bar sticking out of one side is
    /// a frying pan whatever the ring is meant to be, and this icon has already been a hand
    /// mirror once. The outlet sits in the bank, which is where it is.
    /// </summary>
    private void DrawBasinObject()
    {
        // Top of bank.
        P("M2.8,11.0 C3.6,6.6 9.8,5.0 14.2,6.2 C18.8,7.4 20.8,11.0 19.8,14.8 "
          + "C18.8,18.6 13.4,20.8 8.8,19.6 C4.4,18.4 2.0,15.2 2.8,11.0 Z",
          null, GoldDeep, 1.2);

        // The water body, one stage down.
        P("M4.8,11.4 C5.4,8.2 10.0,7.0 13.6,8.0 C17.2,9.0 18.6,11.6 17.8,14.4 "
          + "C17.0,17.2 13.0,18.8 9.6,17.8 C6.2,16.8 4.4,14.4 4.8,11.4 Z",
          IceFil, Ice, 1.1);

        // And the floor.
        P("M7.2,11.8 C7.6,10.0 10.4,9.3 12.6,9.9 C14.8,10.5 15.6,12.0 15.2,13.6 "
          + "C14.7,15.2 12.2,16.1 10.2,15.5 C8.1,14.9 7.0,13.6 7.2,11.8 Z",
          null, F("#3A7CB8"), 1.0);

        // The outlet structure, set into the bank rather than hung off it.
        Rect(16.8, 14.2, 2.8, 2.8, AccentFil, AccentDeep, 1.1);

        // The tag: a leader off the top of bank to a label, which is how a plan names anything.
        Ln(13.0, 6.0, 16.2, 3.4, GoldDeep, 1.0);
        Rect(15.8, 1.4, 7.4, 3.4, GoldFil, GoldDeep, 1.0);
    }

    // ===================== drafting modes (status bar) =====================
    /// <summary>
    /// The function-key toggles. Each draws what its key does rather than a symbol that has
    /// to be learned: a right angle for ortho, a fan of rays for polar, a crosshair landing
    /// on a lattice point for snap, a snap marker on a line end for object snap.
    /// </summary>
    private void DrawDraftingMode(string kind)
    {
        // The snap marker every drafting program draws: a small hollow square on the point.
        void Marker(double x, double y)
        {
            Rect(x - 3, y - 3, 6, 6, null, Gold, 1.6);
            Circ(x, y, 0.9, Gold, null, 0);
        }

        // The crosshairs, with a gap in the middle for the pickbox.
        void Cross(double x, double y, double arm, Brush s)
        {
            Ln(x - arm, y, x - 2, y, s, 1.3);
            Ln(x + 2, y, x + arm, y, s, 1.3);
            Ln(x, y - arm, x, y - 2, s, 1.3);
            Ln(x, y + 2, x, y + arm, s, 1.3);
        }

        switch (kind)
        {
            // A line with the snap marker sitting on its end: that is object snap.
            case "SnapObject":
                Ln(3, 20, 17, 7, Edge, 1.8);
                Ln(17, 7, 21, 3.5, EdgeDeep, 1.1);
                Marker(17, 7);
                break;

            // The same marker, on the corner of a solid.
            case "SnapObject3D":
                AddFace(TopFace, IsoTop, Edge, 1.0, false);
                AddFace(LeftFace, IsoLeft, Edge, 1.0, false);
                AddFace(RightFace, IsoRight, Edge, 1.0, false);
                Marker(20.5, 8);
                break;

            // The drawing grid: lines both ways, one cell picked out.
            case "GridOn":
                Rect(5.5, 5.5, 6, 6, AccentSoft, Accent, 1.3);
                for (int i = 0; i <= 3; i++)
                {
                    double at = 5.5 + i * 4.3;
                    Ln(3, at, 21, at, EdgeDeep, 0.9);
                    Ln(at, 3, at, 21, EdgeDeep, 0.9);
                }
                break;

            // A right angle, with the square corner mark that says it is exactly square.
            case "OrthoMode":
                Ln(5, 19.5, 19.5, 19.5, Accent, 2.2);
                Ln(5, 19.5, 5, 5, Accent, 2.2);
                P("M5,15.5 L9,15.5 L9,19.5", null, Gold, 1.5);
                break;

            // Rays every so many degrees out of one place, with the tracked one lit.
            case "PolarMode":
                for (int i = 0; i < 8; i++)
                {
                    double a = i * Math.PI / 4;
                    Ln(12, 12, 12 + 8.5 * Math.Cos(a), 12 - 8.5 * Math.Sin(a),
                       i == 1 ? Gold : Dim, i == 1 ? 2.0 : 0.9);
                }
                Arcc(12, 12, 5.2, 0, 45, Gold, 1.2);
                Circ(12, 12, 1.3, Accent, null, 0);
                break;

            // A lattice of points, and the crosshairs landed exactly on one.
            case "SnapGrid":
                for (int i = 0; i < 4; i++)
                    for (int j = 0; j < 4; j++)
                        Circ(4.5 + i * 5, 4.5 + j * 5, 0.95, EdgeDeep, null, 0);
                Circ(14.5, 14.5, 2.4, null, Gold, 1.5);
                Cross(14.5, 14.5, 7.5, Accent);
                break;

            // The lines a hovered snap leaves behind to pick along.
            case "SnapTracking":
                var dash = new DoubleCollection { 2.4, 2.0 };
                Dashed(2.5, 7.5, 21.5, 7.5, Gold, 1.2, dash);
                Dashed(16.5, 2.5, 16.5, 21.5, Gold, 1.2, dash);
                Marker(16.5, 7.5);
                Cross(8, 16, 5.5, Accent);
                break;

            // Crosshairs with the length and angle shown at them as they are drawn.
            case "DynamicInput":
                Cross(8, 15, 6.5, Accent);
                Rect(11.5, 3.5, 11, 7.5, Glass, Edge, 1.0);
                Txt("12.5", 12.6, 4.5, Gold, 6.2);
                Ln(8, 15, 11.5, 11.2, EdgeDeep, 0.9);
                break;
        }
    }

    /// <summary>A plain arc, for the icons that need one. Degrees anticlockwise from east.</summary>
    private void Arcc(double cx, double cy, double r, double from, double to, Brush s, double th)
    {
        var pl = new Polyline { Stroke = s, StrokeThickness = th };

        for (int i = 0; i <= 24; i++)
        {
            double a = (from + (to - from) * i / 24.0) * Math.PI / 180;
            pl.Points.Add(new Point(cx + r * Math.Cos(a), cy - r * Math.Sin(a)));
        }

        Root.Children.Add(pl);
    }

    /// <summary>A dashed line, for the tracking icon.</summary>
    private void Dashed(double x1, double y1, double x2, double y2,
                        Brush s, double th, DoubleCollection dash)
    {
        Root.Children.Add(new Line
        {
            X1 = x1, Y1 = y1, X2 = x2, Y2 = y2,
            Stroke = s, StrokeThickness = th, StrokeDashArray = dash,
        });
    }

    private void P(string data, Brush? fill, Brush? stroke, double th)
    {
        var p = new Path { Data = Geometry.Parse(data), StrokeThickness = th, StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
        if (fill != null) p.Fill = fill;
        if (stroke != null) p.Stroke = stroke;
        Root.Children.Add(p);
    }
}
