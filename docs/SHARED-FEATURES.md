# What Architecture 4D and Civil Survey 4D do the same way

The two programs link each other's work, so where they do the same job they should look and behave the
same: one office learns it once. This file is the agreement. When one program changes something listed
here, the other follows, and this file is updated in both repositories.

Status: **Done** in both · **A4D** (Architecture 4D still to do) · **C4D** (Civil Survey 4D still to do).

## 1. Coordinates and the project center

| What | The shared rule | Status |
|---|---|---|
| Coordinate system | The survey: easting, northing, elevation. Working never moves it. | Done |
| Project center | A working point on the job, tied to the survey; views and sheets centre on it. Name defaults to "Project Center". | Done |
| Project north | Degrees **clockwise of true north**, shown as a bearing (`N 12°30'00" E`). Architecture's `AngleToNorth` is its negative. | Done (A4D 1.0.10) |
| Status bar, survey | `E 5020.0560, N 10018.6740`: E then N, labelled, four places, no thousands separator. | A4D done; **C4D**: add the `E`/`N` labels, drop the trailing `, 0` |
| Status bar, project | `P  x, y`: signed distances east and north of the center, along project north, in the program's length format. | Done (A4D 1.0.10) |
| Switching the reading | Click the reading on the status bar. | Done (A4D 1.0.10) |
| Plan marker | Orange (#E89A3C) ring and cross; label lines `NAME`, `E …`, `N …`, `EL …`, `PROJECT NORTH <bearing>` in Consolas; an arrow to the other north (Civil: project north; Architecture: true north). Not pickable. | Done (A4D 1.0.10) |
| Commands | `COORDINATES` (aliases `PROJECTCOORDINATES`, `WORKINGPOINT`, `PROJECTLOCATION`), `SETCENTER` (aliases `PROJECTCENTER`, `PROJECTCENTRE`, `SITECENTER`), `ZOOMCENTER`, `WPSECTION [NORTH\|EAST] [length]`. | A4D done; **C4D**: add `SETCENTER` and `ZOOMCENTER` |
| Coordinates window | Survey (system, datum) · project center (name, E, N, EL; pick; building/drawing middle; the other program's) · project north (degrees clockwise, bearing, True north). | A4D done; C4D done |
| Exchange | `ProjectCenter {Name, East, North, Elevation, ProjectNorth}` both ways (A4D package; C4D `data.json`), plus `VerticalDatum`. | Done |
| On linking | If this side has no center, take the other's. If both have one, say whether they agree (0.01 apart, 1e-4°) and offer to take it. Project north is reported, never applied silently. | A4D done; **C4D**: take the building's center when the drawing has none |

## 2. Sheets and the sheet designer

The Civil Survey 4D sheet system is the fuller one, so it is the shared standard and Architecture 4D adopts it.

| What | The shared rule | Status |
|---|---|---|
| Template files | Civil's `Standards` bundle: one template per `.cs4dsheet` in the library folder, a project's templates, fields and sheet sets as `.cs4dstd`. Both programs read and write the same files. Library folder: `Documents\Civil Survey 4D\Library\Sheets` (Architecture 4D uses it when it exists, else `Documents\Architecture 4D\Library\Sheets`). | Done (A4D 1.0.10) |
| Numbers in template files | A design's `Border`, `Zones.Shade`, a shape's `Kind`, `Weight`, `Fill` and `Justify` are written as numbers (Civil's enum order). Neither program may reorder or insert into those enums; new values go at the end. Template `Category` is written as a word. | Done |
| Built-in templates | Civil's C-PLAN, C-DETAIL, S-BOUNDARY, C-TITLE and Architecture's A-PLAN, A-ELEV, A-SECT, A-SCHED, A-TITLE (ARCH D, same title block, heavy-and-thin border), shipped by both. Category `Architecture` is written as a word. | A4D done; **C4D**: add the five A- templates and the `Architecture` category at the end of its enum |
| Sheet designer | `SHEETDESIGNER`: border, zones, lines, boxes, text, smart fields, viewport frames, revision block, north arrow, scale bar, logo region; snap, zoom, pan. Architecture 4D runs Civil's designer code. | Done (A4D 1.0.10) |
| Smart fields | Civil's keys (`PROJECT`, `CLIENT`, `SHEET_TITLE`, `SHEET_NO`, `SHEET_OF`, `DRAWN_BY`, `CHECKED_BY`, `ISSUE_DATE`, `REVISION`, `SCALE`, `FIRM`, …), project- and sheet-scoped values (`SHEETFIELDS`, alias `PROJECTDATA`). | Done (A4D 1.0.10) |
| Sheet sizes | One list, same names: ANSI A–E (`ANSI D (22 x 34)`), ARCH B–E (`ARCH D (24 x 36)`, `ARCH B (12 x 18)`), ISO A1 and A3 (`ISO A1 (594 x 841 mm)`). Old names keep reading. | A4D done; **C4D**: add ARCH B and the ISO sizes |
| Scales | One list: engineering (1"=1' … 500'), architectural (3"=1'-0" … 1/16"=1'-0"), metric (1:1 … 1:200). | **A4D** (engineering list beyond the site scales, metric) |
| Scale bar, revision block | On sheets and in templates; the bar divided by Civil's `ScaleBarSetup`; `SCALEBAR`, `REVISIONS`. | Done (A4D 1.0.10) |
| Numbering and sets | `SHEETNUMBER <prefix> [start]`; sheet sets from templates. | A4D: numbering done, sets read and written but no `SHEETSET` from a preset yet |
| North arrow | Six styles, company name in the middle, turned to true north. | Done |
| Office preferences | North arrow style and company name in one shared file both read (`%APPDATA%\VC Entertainment\office.json`: `{"NorthArrowStyle": "Survey", "CompanyName": "…"}`); it wins over each program's own setting, and saving writes both, keeping other keys. | A4D done; **C4D** |
| Plotting | `PLOTSHEET` / `BATCHPLOT` (aliases `PUBLISH`, `PLOTALL`) to PDF, PNG or JPG. | Done (A4D 1.0.10) |

## 3. Everything else both programs have

| What | The shared rule | Status |
|---|---|---|
| Help | A Help tab with Help (a window of topics for every command, F1), What's New, Commands, Suggest a Feature, Report a Problem, Check for Updates, Licence, About. | **C4D** (help window, What's New, feedback) |
| Updates | Daily check, install and restart, publisher VC Entertainment LLC. | Done |
| Text and dimension styles | `TEXTSTYLE` with Civil's style fields. | **A4D** |
| Layers | Layer manager, groups and states. | **A4D** (Architecture works by category; later) |
| Link menu | `LINKCAD` lists links, tick to show, reload, unlink; changed links flagged on the status bar. | Done |
