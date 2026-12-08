from __future__ import annotations

import math
from datetime import datetime, timezone

import pandas as pd
import plotly.express as px
import plotly.graph_objects as go
import streamlit as st

from ipc import append_history, connection_status, get_data_directory, read_acknowledgement, read_snapshot, write_command

try:
    from flood_ml import extract_live_features, load_historical_rainfall, predict_impacts, train_or_load_models, validate_forecasts
    ML_IMPORT_ERROR: str | None = None
except Exception as exception:  # Keep telemetry and controls usable when optional ML setup is incomplete.
    ML_IMPORT_ERROR = str(exception)


PAGES = ("Overview", "Village Map", "Buildings", "Roads", "Rescue Operations", "ML Forecast", "Rainfall History")
RISK_COLORS = {"Safe": "#42c878", "Low": "#a6d96a", "Moderate": "#ffd54f", "High": "#ff8c42", "Critical": "#e63946"}

st.set_page_config(page_title="FloodLens Digital Twin", page_icon="🌧️", layout="wide")
st.markdown(
    """
    <style>
      .block-container {padding-top: 1.0rem; padding-bottom: 1.5rem;}
      div[data-testid="stMetric"] {background:#111b27;border:1px solid #26384a;padding:.7rem;border-radius:.65rem;}
      .status-ok {color:#41d17d;font-weight:700}.status-bad {color:#ff6b6b;font-weight:700}
      div[role="radiogroup"] {gap:.35rem;flex-wrap:wrap}
      div[role="radiogroup"] label {background:#162433;border:1px solid #2b4054;padding:.3rem .7rem;border-radius:.45rem}
    </style>
    """,
    unsafe_allow_html=True,
)

for key, default in (
    ("history", []), ("last_snapshot", None), ("last_command_id", None),
    ("forecast_key", None), ("forecast", None), ("forecast_features", None), ("forecast_error", None),
):
    if key not in st.session_state:
        st.session_state[key] = default


if ML_IMPORT_ERROR is None:
    @st.cache_resource(show_spinner="Preparing deterministic FloodLens forecast model…")
    def cached_model_bundle():
        return train_or_load_models()

    @st.cache_data(show_spinner=False)
    def cached_rainfall_history() -> pd.DataFrame:
        return load_historical_rainfall()


def send(command_type: str, **values: object) -> None:
    st.session_state.last_command_id = write_command(command_type, **values)


def as_dataframes(snapshot: dict) -> tuple[pd.DataFrame, pd.DataFrame, pd.DataFrame]:
    return (
        pd.DataFrame(snapshot.get("buildings", [])),
        pd.DataFrame(snapshot.get("roads", [])),
        pd.DataFrame(snapshot.get("terrainRegions", [])),
    )


def current_forecast(snapshot: dict | None) -> list[dict] | None:
    if snapshot is None or ML_IMPORT_ERROR is not None:
        return st.session_state.forecast
    key = (str(snapshot.get("runId", "")), int(snapshot.get("sequence", -1)))
    if st.session_state.forecast_key == key:
        return st.session_state.forecast
    previous = st.session_state.forecast_key
    if previous and previous[0] == key[0] and key[1] - previous[1] < 2:
        return st.session_state.forecast
    try:
        features = extract_live_features(snapshot, st.session_state.history)
        forecasts = predict_impacts(cached_model_bundle(), features)
        validate_forecasts(forecasts)
        st.session_state.forecast_key = key
        st.session_state.forecast = forecasts
        st.session_state.forecast_features = features
        st.session_state.forecast_error = None
    except Exception as exception:
        st.session_state.forecast_error = str(exception)
    return st.session_state.forecast


def render_controls(snapshot: dict, connected: bool, age: float) -> None:
    simulation = snapshot.get("simulation", {})
    scenario = snapshot.get("scenario", {})
    with st.sidebar:
        st.header("FloodLens Control")
        status_class = "status-ok" if connected else "status-bad"
        label = "CONNECTED" if connected else "STALE / DISCONNECTED"
        age_text = f"{age:.1f}s old" if age != float("inf") else "no snapshot"
        st.markdown(f'<span class="{status_class}">● {label}</span> · {age_text}', unsafe_allow_html=True)
        st.caption(str(get_data_directory()))
        st.progress(float(scenario.get("progress", 0.0)), text=f"Scenario: {scenario.get('phase', 'Unknown')}")
        first, second = st.columns(2)
        if first.button("Start scenario", use_container_width=True, disabled=not connected):
            send("start_scenario")
        if second.button("Pause / resume", use_container_width=True, disabled=not connected):
            send("toggle_pause")
        first, second = st.columns(2)
        if first.button("Reset", type="primary", use_container_width=True, disabled=not connected):
            send("reset")
        overlay = bool(snapshot.get("overlayVisible", False))
        if second.button("Hide overlay" if overlay else "Show overlay", use_container_width=True, disabled=not connected):
            send("set_overlay", boolValue=not overlay)
        st.subheader("Manual environment")
        st.caption("Applying these values exits the staged scenario and starts manual simulation mode.")
        with st.form("manual_inputs"):
            rainfall = st.number_input("Rainfall (mm/h)", 0.0, 300.0, float(simulation.get("rainfallMmPerHour", 0.0)), 5.0)
            drainage = st.number_input("Drainage rate", 0.0, 1.0, float(simulation.get("drainageRate", 0.0)), 0.001, format="%.3f")
            river = st.number_input("River level (m)", 0.0, 8.0, float(simulation.get("riverLevel", 0.57)), 0.1)
            if st.form_submit_button("Apply manual inputs", use_container_width=True, disabled=not connected):
                send("apply_manual_inputs", rainfall=rainfall, drainage=drainage, riverLevel=river)
        acknowledgement = read_acknowledgement()
        pending = st.session_state.last_command_id
        if pending and (not acknowledgement or acknowledgement.get("commandId") != pending):
            st.info("Command queued; waiting for Unity…")
        elif acknowledgement:
            (st.success if acknowledgement.get("success") else st.error)(acknowledgement.get("message", "Command processed."))


def render_forecast_summary(forecasts: list[dict] | None) -> None:
    st.subheader("Advisory ML forecast")
    if not forecasts:
        message = st.session_state.forecast_error or ML_IMPORT_ERROR or "Waiting for live telemetry."
        st.warning(f"Forecast unavailable: {message}")
        return
    row = forecasts[-1]
    probability = float(row["probability"])
    columns = st.columns(4)
    columns[0].metric("30-minute flood risk", row["risk"], f"{probability:.0%} probability")
    columns[1].metric("Predicted peak water", f"{row['peakWaterLevel']:.2f} m")
    columns[2].metric("Flooded buildings", row["floodedBuildings"])
    columns[3].metric("Blocked roads", row["blockedRoads"])
    if probability >= 0.75:
        st.error("Critical advisory forecast: prepare evacuation and rescue resources. Unity remains authoritative.")
    elif probability >= 0.50:
        st.warning("High advisory forecast: monitor lowland routes and vulnerable buildings.")


def render_overview(snapshot: dict, buildings: pd.DataFrame, roads: pd.DataFrame, forecasts: list[dict] | None) -> None:
    simulation, scenario, summary = snapshot["simulation"], snapshot["scenario"], snapshot["summary"]
    columns = st.columns(4)
    columns[0].metric("Scenario", scenario.get("phase", "Unknown"), f"{scenario.get('progress', 0) * 100:.0f}%")
    columns[1].metric("Rainfall", f"{simulation.get('rainfallMmPerHour', 0):.0f} mm/h")
    columns[2].metric("River level", f"{simulation.get('riverLevel', 0):.2f} m")
    columns[3].metric("Flood water", f"{simulation.get('waterLevel', 0):.2f} m")
    columns = st.columns(4)
    columns[0].metric("Flooded buildings", f"{summary.get('floodedBuildings', 0)} / {summary.get('buildingCount', 0)}")
    columns[1].metric("Affected occupants", f"{summary.get('affectedOccupants', 0):,}")
    columns[2].metric("Flooded roads", f"{summary.get('floodedRoads', 0)} / {summary.get('roadCount', 0)}")
    columns[3].metric("Blocked roads", summary.get("blockedRoads", 0))
    render_forecast_summary(forecasts)

    history = pd.DataFrame(st.session_state.history)
    left, right = st.columns([2, 1])
    with left:
        if not history.empty:
            step = max(1, math.ceil(len(history) / 1200))
            visible = history.iloc[::step]
            levels = visible.melt(id_vars=["unityTimeSeconds"], value_vars=["rainfall", "riverLevel", "waterLevel"], var_name="Metric", value_name="Value")
            figure = px.line(levels, x="unityTimeSeconds", y="Value", color="Metric", title="Live hydrology")
            figure.update_layout(height=340, margin=dict(l=10, r=10, t=45, b=10), uirevision=snapshot.get("runId"))
            st.plotly_chart(figure, use_container_width=True, key="overview_hydrology")
    with right:
        risk = pd.DataFrame({"Risk": ["Safe", "Low", "Moderate", "High", "Critical"], "Buildings": [summary.get("safeRisk", 0), summary.get("lowRisk", 0), summary.get("moderateRisk", 0), summary.get("highRisk", 0), summary.get("criticalRisk", 0)]})
        figure = px.bar(risk, x="Risk", y="Buildings", color="Risk", color_discrete_map=RISK_COLORS, title="Building risk distribution")
        figure.update_layout(height=340, showlegend=False, margin=dict(l=10, r=10, t=45, b=10), uirevision=snapshot.get("runId"))
        st.plotly_chart(figure, use_container_width=True, key="overview_risk")

    alerts: list[str] = []
    if not buildings.empty:
        for row in buildings[buildings["risk"].isin(["High", "Critical"])].itertuples():
            alerts.append(f"Building {row.id} — {row.name}: {row.risk} risk, {row.floodDepth:.2f} m external depth")
    if not roads.empty:
        for row in roads[roads["blocked"] == True].itertuples():  # noqa: E712
            alerts.append(f"Road blocked — {row.id}: {row.name} ({row.floodDepth:.2f} m)")
    with st.expander(f"Active alerts ({len(alerts)})", expanded=bool(alerts)):
        for alert in alerts:
            st.warning(alert)
        if not alerts:
            st.success("No high-severity flood alerts.")


def render_live_map(snapshot: dict, buildings: pd.DataFrame, roads: pd.DataFrame, regions: pd.DataFrame) -> None:
    figure = go.Figure()
    for row in roads.to_dict("records") if not roads.empty else []:
        status = "Blocked" if row.get("blocked") else "Flooded" if row.get("flooded") else "Open"
        color = {"Open": "#596775", "Flooded": "#ffad42", "Blocked": "#e63946"}[status]
        centerline = row.get("centerline") or []
        if centerline:
            figure.add_trace(go.Scatter(x=[p.get("x", 0) for p in centerline], y=[p.get("z", 0) for p in centerline], mode="lines", showlegend=False, name=str(row.get("id")), line=dict(color=color, width=max(3, float(row.get("width", 4)))), text=f"{row.get('id')} · {row.get('name')}<br>{status}<br>Depth: {row.get('floodDepth', 0):.2f} m", hovertemplate="%{text}<extra></extra>"))
    if not buildings.empty:
        symbols = buildings.apply(lambda row: "star" if row["criticalInfrastructure"] or row["type"] == "Shelter" else "circle", axis=1)
        sizes = 9 + (buildings["occupants"].clip(lower=0) ** 0.5).clip(upper=18)
        figure.add_trace(go.Scatter(x=buildings["x"], y=buildings["z"], mode="markers", name="Buildings", marker=dict(size=sizes, color=buildings["risk"].map(RISK_COLORS), symbol=symbols, line=dict(width=1, color="#ecf3fa")), text=buildings["id"] + " · " + buildings["name"] + "<br>Risk: " + buildings["risk"], hovertemplate="%{text}<extra></extra>"))
    if not regions.empty:
        figure.add_trace(go.Scatter(x=regions["x"], y=regions["z"], mode="markers+text", name="Terrain regions", marker=dict(size=12, color="#5bc0eb", symbol="diamond-open"), text=regions["type"], textposition="top center"))
    for vehicle in snapshot.get("rescue", {}).get("vehicles", []):
        route = vehicle.get("route") or []
        if route:
            route_color = "#39d353" if vehicle.get("leg") == "IncidentToShelter" else "#00d9ff"
            figure.add_trace(go.Scatter(x=[p.get("x", 0) for p in route], y=[p.get("z", 0) for p in route], mode="lines", line=dict(color=route_color, width=4, dash="dash"), name=f"{vehicle.get('id')} route"))
        figure.add_trace(go.Scatter(x=[vehicle.get("x", 0)], y=[vehicle.get("z", 0)], mode="markers+text", marker=dict(size=15, color="#ff3b30", symbol="triangle-up", line=dict(width=2, color="white")), text=[vehicle.get("id", "Rescue")], textposition="top center", name=vehicle.get("id", "Rescue")))
    figure.update_layout(title="Live road network and evacuation routes", height=690, xaxis_title="World X (m)", yaxis_title="World Z (m)", xaxis=dict(scaleanchor="y", scaleratio=1), margin=dict(l=10, r=10, t=50, b=10), legend=dict(orientation="h"), uirevision=snapshot.get("runId"))
    st.plotly_chart(figure, use_container_width=True, key="village_map")


def render_buildings(buildings: pd.DataFrame) -> None:
    if buildings.empty:
        st.info("No tracked buildings were published.")
        return
    search = st.text_input("Search buildings", placeholder="ID or name", key="building_search")
    risks = st.multiselect("Risk", ["Safe", "Low", "Moderate", "High", "Critical"], key="building_risk")
    filtered = buildings.copy()
    if search:
        filtered = filtered[filtered["id"].str.contains(search, case=False, na=False) | filtered["name"].str.contains(search, case=False, na=False)]
    if risks:
        filtered = filtered[filtered["risk"].isin(risks)]
    st.dataframe(filtered, use_container_width=True, hide_index=True)


def render_roads(roads: pd.DataFrame) -> None:
    if roads.empty:
        st.info("No tracked roads were published.")
        return
    filtered = roads.copy()
    filtered["state"] = filtered.apply(lambda row: "Blocked" if row["blocked"] else "Flooded" if row["flooded"] else "Open", axis=1)
    status = st.selectbox("State", ["All", "Open", "Flooded", "Blocked"], key="road_state")
    if status != "All":
        filtered = filtered[filtered["state"] == status]
    chart = filtered.melt(id_vars=["id"], value_vars=["floodDepth", "warningDepth", "blockedDepth"], var_name="Measurement", value_name="Depth")
    figure = px.bar(chart, x="id", y="Depth", color="Measurement", barmode="group", title="Road depth versus thresholds")
    figure.update_layout(height=380, margin=dict(l=10, r=10, t=45, b=10), uirevision="roads")
    st.plotly_chart(figure, use_container_width=True, key="roads_chart")
    st.dataframe(filtered.drop(columns=["centerline"], errors="ignore"), use_container_width=True, hide_index=True)


def render_rescue(snapshot: dict) -> None:
    rescue = snapshot.get("rescue", {})
    vehicles = pd.DataFrame(rescue.get("vehicles", []))
    first, second, third = st.columns(3)
    first.metric("Evacuated occupants", int(rescue.get("evacuatedOccupants", 0)))
    second.metric("Active vehicles", int((vehicles["state"] != "Idle").sum()) if not vehicles.empty else 0)
    third.metric("Unreachable incidents", int(rescue.get("unreachableIncidents", 0)))
    if vehicles.empty:
        st.info("Unity has not published rescue vehicles yet.")
        return
    st.dataframe(vehicles.drop(columns=["route", "roadIds"], errors="ignore"), use_container_width=True, hide_index=True)
    for vehicle in vehicles.to_dict("records"):
        st.progress(float(vehicle.get("progress", 0.0)), text=f"{vehicle.get('id')} — {vehicle.get('state')}")


def render_ml_forecast(forecasts: list[dict] | None) -> None:
    st.warning("Illustrative ML forecast only — not a hydraulic model, certified flood map, or engineering prediction.")
    if ML_IMPORT_ERROR:
        st.error(f"ML dependencies are unavailable: {ML_IMPORT_ERROR}. Run .\\setup.cmd from Dashboard.")
        return
    if st.session_state.forecast_error:
        st.error(f"The last forecast update failed: {st.session_state.forecast_error}")
    if not forecasts:
        st.info("Start Unity Play Mode to produce a live forecast.")
        return
    frame = pd.DataFrame(forecasts)
    columns = st.columns(3)
    for column, row in zip(columns, forecasts):
        with column:
            st.metric(f"{row['horizonMinutes']}-minute risk", row["risk"], f"{row['probability']:.0%} probability")
            st.write(f"Peak water: **{row['peakWaterLevel']:.2f} m**")
            st.write(f"Flooded buildings: **{row['floodedBuildings']}**")
            st.write(f"Blocked roads: **{row['blockedRoads']}**")
    figure = go.Figure()
    figure.add_bar(x=frame["horizonMinutes"].astype(str) + " min", y=frame["probability"] * 100, marker_color=[RISK_COLORS.get(risk, "#5bc0eb") for risk in frame["risk"]])
    figure.update_layout(title="Predicted flood probability", yaxis_title="Probability (%)", yaxis_range=[0, 100], height=350, uirevision="ml-forecast")
    st.plotly_chart(figure, use_container_width=True, key="forecast_probability")
    bundle = cached_model_bundle()
    metrics = []
    for horizon, values in bundle["metrics"].items():
        metrics.append({"Horizon": f"{horizon} min", "ROC-AUC": values["roc_auc"], "Peak water MAE (m)": values["peak_water_mae"], "Flooded buildings MAE": values["flooded_buildings_mae"], "Blocked roads MAE": values["blocked_roads_mae"]})
    with st.expander("Model inputs and synthetic holdout metrics"):
        st.caption("Metrics measure fit to synthetic simulator-derived samples, not real-world forecast accuracy.")
        st.dataframe(pd.DataFrame(metrics), use_container_width=True, hide_index=True)
        st.json(st.session_state.forecast_features or {})


def render_rainfall_history() -> None:
    st.warning("Synthetic sample data for the fictional FloodLens village — not observations from Topi or any weather station.")
    if ML_IMPORT_ERROR:
        st.error(f"Rainfall dependencies are unavailable: {ML_IMPORT_ERROR}. Run .\\setup.cmd from Dashboard.")
        return
    try:
        frame = cached_rainfall_history().copy()
    except Exception as exception:
        st.error(f"Could not load synthetic rainfall data: {exception}")
        return
    frame["year"] = frame["date"].dt.year
    frame["month"] = frame["date"].dt.month
    annual = frame.groupby("year", as_index=False)["rainfall_mm"].sum()
    monthly = frame.groupby("month", as_index=False)["rainfall_mm"].mean()
    columns = st.columns(4)
    columns[0].metric("Coverage", f"{frame['date'].min().year}–{frame['date'].max().year}")
    columns[1].metric("Total synthetic rain", f"{frame['rainfall_mm'].sum():,.0f} mm")
    columns[2].metric("Wettest synthetic day", f"{frame['rainfall_mm'].max():.1f} mm")
    columns[3].metric("Monsoon share", f"{frame.loc[frame['monsoon_season'], 'rainfall_mm'].sum() / frame['rainfall_mm'].sum():.0%}")
    left, right = st.columns(2)
    with left:
        figure = px.line(frame, x="date", y="rainfall_mm", title="Daily synthetic rainfall")
        figure.update_layout(height=330, uirevision="historical-daily")
        st.plotly_chart(figure, use_container_width=True, key="historical_daily")
        figure = px.bar(annual, x="year", y="rainfall_mm", title="Annual synthetic rainfall totals")
        figure.update_layout(height=330, uirevision="historical-annual")
        st.plotly_chart(figure, use_container_width=True, key="historical_annual")
    with right:
        figure = px.bar(monthly, x="month", y="rainfall_mm", title="Mean daily rainfall by month")
        figure.update_layout(height=330, uirevision="historical-monthly")
        st.plotly_chart(figure, use_container_width=True, key="historical_monthly")
        monsoon = frame.groupby("monsoon_season", as_index=False)["rainfall_mm"].mean()
        monsoon["Period"] = monsoon["monsoon_season"].map({True: "Monsoon (Jun–Sep)", False: "Other months"})
        figure = px.bar(monsoon, x="Period", y="rainfall_mm", title="Monsoon comparison")
        figure.update_layout(height=330, uirevision="historical-monsoon")
        st.plotly_chart(figure, use_container_width=True, key="historical_monsoon")
    st.subheader("Largest synthetic rainfall events")
    st.dataframe(frame.nlargest(20, "rainfall_mm")[["date", "rainfall_mm", "max_hourly_intensity_mm_h", "antecedent_7d_mm", "monsoon_season"]], use_container_width=True, hide_index=True)
    st.download_button("Download synthetic rainfall CSV", frame.drop(columns=["year", "month"]).to_csv(index=False).encode("utf-8"), "floodlens_synthetic_rainfall.csv", "text/csv")


@st.fragment(run_every=0.25)
def live_dashboard(page: str) -> None:
    fresh = read_snapshot()
    if fresh is not None:
        st.session_state.last_snapshot = fresh
    snapshot = st.session_state.last_snapshot
    if snapshot is not None:
        append_history(st.session_state, snapshot)

    if snapshot is None:
        with st.sidebar:
            st.error("Unity is not publishing data yet.")
            st.caption(f"Expected snapshot: {get_data_directory() / 'snapshot.json'}")
        st.info("Open FloodLens_Main and enter Play Mode. Rainfall History remains available without Unity.")
        return

    connected, age = connection_status(snapshot)
    render_controls(snapshot, connected, age)
    if not connected:
        st.error(f"Unity telemetry is stale ({age:.1f} seconds old). Displaying the last valid data and forecast.")
    buildings, roads, regions = as_dataframes(snapshot)
    forecasts = current_forecast(snapshot) if page in ("Overview", "ML Forecast") else st.session_state.forecast
    if page == "Overview":
        render_overview(snapshot, buildings, roads, forecasts)
    elif page == "Village Map":
        render_live_map(snapshot, buildings, roads, regions)
    elif page == "Buildings":
        render_buildings(buildings)
    elif page == "Roads":
        render_roads(roads)
    elif page == "Rescue Operations":
        render_rescue(snapshot)
    elif page == "ML Forecast":
        render_ml_forecast(forecasts)
    st.caption(f"Run {snapshot.get('runId', 'unknown')} · sequence {snapshot.get('sequence', 0)} · {datetime.now(timezone.utc).strftime('%H:%M:%S UTC')}")


st.title("FloodLens Real-Time Digital Twin")
selected_page = st.radio("Dashboard page", PAGES, horizontal=True, label_visibility="collapsed", key="dashboard_page")
if selected_page == "Rainfall History":
    render_rainfall_history()
else:
    live_dashboard(selected_page)
