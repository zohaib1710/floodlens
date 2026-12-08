# FloodLens

A village flood simulation in Unity with a live Python dashboard.

- Flood scenarios with building and road risk levels
- Three rescue vehicles that reroute as roads flood
- Streamlit dashboard linked to Unity through local JSON files
- Random Forest forecasts trained on **synthetic** data

This is a demonstration, not a certified flood warning or dispatch system.

## Run it

1. Open the folder in Unity 2022.3.5f1.
2. Run **FloodLens > Generate Realistic Village** to rebuild the scene.
3. In `Dashboard/`, run `setup.cmd`, then `run.cmd`. See [Dashboard/README.md](Dashboard/README.md).
4. Open `FloodLens_Main` and enter Play Mode.

## Assets

Some third-party Unity asset packs used in the original visuals are not included, so parts of the scene look different.
Included CC0 assets from Kenney and Poly Haven are credited in
[THIRD_PARTY_NOTICES.md](Assets/FloodLens/ThirdParty/THIRD_PARTY_NOTICES.md).
