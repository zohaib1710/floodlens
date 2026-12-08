using UnityEngine;

namespace FloodLens.Flood
{
    public sealed class FloodWeatherController : MonoBehaviour
    {
        [SerializeField] private FloodSimulationController simulation;
        [SerializeField] private ParticleSystem rainfallParticles;
        [SerializeField] private Light sun;
        [SerializeField] private Color drySunColor = new Color(1f, 0.94f, 0.84f);
        [SerializeField] private Color stormSunColor = new Color(0.55f, 0.62f, 0.68f);
        [SerializeField] private float drySunIntensity = 1.15f;
        [SerializeField] private float stormSunIntensity = 0.42f;

        private Color dryFogColor;
        private float dryFogDensity;

        public void Configure(FloodSimulationController simulationController, ParticleSystem rain, Light directionalLight)
        {
            simulation = simulationController;
            rainfallParticles = rain;
            sun = directionalLight;
        }

        private void Start()
        {
            dryFogColor = RenderSettings.fogColor;
            dryFogDensity = RenderSettings.fogDensity;
        }

        private void Update()
        {
            if (simulation == null) return;
            float storm = Mathf.Clamp01(simulation.RainfallIntensity / 110f);

            if (rainfallParticles != null)
            {
                var emission = rainfallParticles.emission;
                emission.rateOverTime = Mathf.Lerp(0f, 1600f, storm);
                if (storm > 0.01f && !rainfallParticles.isPlaying) rainfallParticles.Play();
                else if (storm <= 0.01f && rainfallParticles.isPlaying) rainfallParticles.Stop();
            }

            if (sun != null)
            {
                sun.color = Color.Lerp(drySunColor, stormSunColor, storm);
                sun.intensity = Mathf.Lerp(drySunIntensity, stormSunIntensity, storm);
            }

            RenderSettings.fogColor = Color.Lerp(dryFogColor, new Color(0.31f, 0.38f, 0.43f), storm);
            RenderSettings.fogDensity = Mathf.Lerp(dryFogDensity, 0.011f, storm);
        }
    }
}
