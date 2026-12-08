# FloodLens real-time dashboard

The dashboard exchanges local JSON files with Unity. It does not open a network port for Unity and does not require a Unity package.

## Setup

Double-click `setup.cmd`, or run the following from PowerShell in this directory:

```powershell
.\setup.cmd
.\run.cmd
```

The `.cmd` launchers apply an execution-policy bypass only to their child PowerShell process, which also works on systems that block direct `.ps1` execution.

Then open `FloodLens_Main` in Unity and enter Play Mode. The generated scene must contain `FloodLensRealtimeBridge`; regenerate it through **FloodLens > Generate Realistic Village** after scripts compile.

The **Village Map** draws the complete road centerlines, current open/flooded/blocked state, three rescue vehicles, and their live routes. The **Rescue Operations** tab reports assignments, passengers, evacuation totals, route progress, and unreachable incidents. Unity reroutes automatically whenever a road floods, blocks, clears, or reopens.

Rescue behavior is an illustrative emergency-planning model: each vehicle carries 20 people, prioritizes the most urgent flooded building, travels to the nearest reachable safe shelter, and returns or accepts another assignment. It is not a certified dispatch or traffic-routing system.

## Advisory ML forecast

The **ML Forecast** page predicts illustrative 5-, 15-, and 30-minute flood probability, peak water elevation, flooded buildings, and blocked roads. Models use deterministic synthetic training data and never control Unity or rescue routing. The first dashboard run trains and caches models under `%LOCALAPPDATA%\FloodLens\Models`; later runs reuse that cache.

The **Rainfall History** page contains ten years of deterministic daily sample data. It is explicitly synthetic and does not represent observations from Topi or any real weather station. Recreate both checked-in datasets with:

```powershell
.\.venv\Scripts\python.exe .\data_generator.py
```

The dashboard now refreshes at 250 ms and renders only the selected page, reducing work from hidden charts while retaining every existing view. Advisory forecasts update at up to 2 Hz so model inference cannot starve map or telemetry rendering.

The default exchange directory is `%LOCALAPPDATA%\FloodLens\Realtime`. To use another location, set `FLOODLENS_DATA_DIR` to the same absolute directory before launching both Unity and Streamlit.

## Controls

- **Start scenario** runs the staged monsoon sequence.
- **Pause / resume** controls the active staged or manual simulation.
- **Reset** returns to the dry baseline.
- **Show / hide overlay** controls the Unity terrain-risk overlay.
- **Apply manual inputs** exits the staged scenario, applies rainfall, drainage, and river level together, and starts manual simulation mode.

## Tests

```powershell
.\.venv\Scripts\python.exe -m unittest discover -s tests -v
```
