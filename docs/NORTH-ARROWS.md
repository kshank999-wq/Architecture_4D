# North arrows

**View ▸ North Arrow**, or `NORTHARROW [style] [company name]`.

There are six styles, the same as Civil Survey 4D:
- `Survey`;
- `Classic`;
- `CompassRose`;
- `Needle`;
- `Modern`;
- `Star`.

Each has the company name set in its middle; a long name breaks onto two lines and shrinks to fit. The choice is kept in the office preferences (`%APPDATA%\Architecture4D\preferences.json`) for every project.

Every plan and site plan draws the arrow turned to true north. The model's +Y is up the paper, and the arrow turns by the angle to north the other way.

## Project north with the shared project center

The coordination package's `ProjectCenter` and the Civil companion file's `ProjectCenter` both carry an optional `ProjectNorth`, in degrees clockwise of north:

- Architecture 4D writes its own: the negative of its angle to north.
- It reads Civil Survey 4D's and says how far apart the two are. It never turns the model; ALIGNCIVIL does that, on purpose.
- A center without `ProjectNorth` reads as before.
