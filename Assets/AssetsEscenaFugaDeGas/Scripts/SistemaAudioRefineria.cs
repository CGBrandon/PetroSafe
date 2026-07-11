using UnityEngine;

/// <summary>
/// Gestiona el sistema de audio de la escena de fuga de gas.
///
/// CONFIGURACIÓN EN EL INSPECTOR:
/// 1. Adjunta este script a cualquier GameObject (ej: el GasEmergencyManager).
/// 2. Arrastra tus archivos de audio (.mp3 / .wav / .ogg) a los campos correspondientes.
/// 3. Si dejas un campo vacío, se usará un sonido procedural de respaldo automáticamente.
///
/// SONIDOS ESPERADOS:
///   - Ambiente Refinería  → sonido de fondo continuo de la planta (loop)
///   - Alarma de Fuga      → alarma industrial que suena cuando hay fuga de gas (loop)
/// </summary>
public class SistemaAudioRefineria : MonoBehaviour
{
    // ── Inspector: Clips de Audio ──────────────────────────────────────────────

    [Header("Tus Archivos de Audio")]
    [Tooltip("Clip de ambiente: sonido continuo de maquinaria / refinería en operación normal. " +
             "Se reproduce en loop desde que inicia la escena.\n" +
             "Si lo dejas vacío, se generará un sonido procedural de respaldo.")]
    [SerializeField] private AudioClip clipAmbienteRefineria;

    [Tooltip("Clip de alarma: se activa cuando hay una fuga de gas activa. " +
             "Se reproduce en loop hasta que se cierra la válvula.\n" +
             "Si lo dejas vacío, se generará una alarma procedural de respaldo.")]
    [SerializeField] private AudioClip clipAlarmaFuga;

    // ── Inspector: Configuración de Volumen ────────────────────────────────────

    [Header("Volúmenes")]
    [Tooltip("Volumen del sonido de ambiente de refinería. 0 = silencio, 1 = máximo.")]
    [Range(0f, 1f)]
    [SerializeField] private float volumenAmbiente = 0.20f;

    [Tooltip("Volumen de la alarma de fuga de gas. 0 = silencio, 1 = máximo.")]
    [Range(0f, 1f)]
    [SerializeField] private float volumenAlarma = 0.55f;

    // ── Inspector: Opciones Avanzadas ──────────────────────────────────────────

    [Header("Opciones Avanzadas (Opcional)")]
    [Tooltip("Si está activo, el audio de ambiente se reproducirá en 3D " +
             "posicionado en este GameObject. Desactívalo para un sonido omnidireccional (recomendado).")]
    [SerializeField] private bool ambienteEspacial = false;

    [Tooltip("Si está activo, la alarma se reproducirá en 3D posicionada en la válvula. " +
             "Desactívalo para que se escuche igual desde cualquier parte del nivel.")]
    [SerializeField] private bool alarmaEspacial = false;

    [Header("Respaldo Procedural (solo si no hay clip asignado)")]
    [Tooltip("Frecuencia base del zumbido procedural de maquinaria, en Hz.")]
    [Range(40f, 200f)]
    [SerializeField] private float frecuenciaAmbienteProcedural = 80f;

    [Tooltip("Frecuencia del tono alto de la alarma procedural, en Hz.")]
    [Range(400f, 1400f)]
    [SerializeField] private float frecuenciaAltaAlarmaProcedural = 880f;

    [Tooltip("Frecuencia del tono bajo de la alarma procedural, en Hz.")]
    [Range(200f, 800f)]
    [SerializeField] private float frecuenciaBajaAlarmaProcedural = 660f;

    [Tooltip("Velocidad de pulso (woop-woop) de la alarma procedural.")]
    [Range(0.3f, 3f)]
    [SerializeField] private float velocidadPulsoAlarmaProcedural = 1.2f;

    // ── AudioSources ───────────────────────────────────────────────────────────

    private AudioSource _sourceAmbiente;
    private AudioSource _sourceAlarma;

    // Clips generados proceduralmente (se limpian en OnDestroy)
    private AudioClip _clipAmbienteProcedural;
    private AudioClip _clipAlarmaProcedural;

    private const int SampleRate = 44100;

    // ── Acceso Público ─────────────────────────────────────────────────────────

    /// <summary>AudioSource del ambiente de refinería.</summary>
    public AudioSource SourceAmbiente => _sourceAmbiente;

    /// <summary>AudioSource de la alarma de fuga de gas.</summary>
    public AudioSource SourceAlarma => _sourceAlarma;

    // ── Unity Lifecycle ────────────────────────────────────────────────────────

    private void Awake()
    {
        ConfigurarAudioSources();
    }

    private void OnDestroy()
    {
        if (_clipAmbienteProcedural != null) Destroy(_clipAmbienteProcedural);
        if (_clipAlarmaProcedural   != null) Destroy(_clipAlarmaProcedural);
    }

    // ── Configuración ──────────────────────────────────────────────────────────

    private void ConfigurarAudioSources()
    {
        // ── Ambiente ──────────────────────────────────────────────────────────
        AudioClip clipAmb = clipAmbienteRefineria;
        if (clipAmb == null)
        {
            _clipAmbienteProcedural = GenerarAmbienteProcedural(duracionSegundos: 4f);
            clipAmb = _clipAmbienteProcedural;
            Debug.Log("[SistemaAudioRefineria] Usando ambiente procedural de respaldo. " +
                      "Asigna 'Clip Ambiente Refineria' en el Inspector para usar tu propio audio.");
        }
        else
        {
            Debug.Log($"[SistemaAudioRefineria] ✔ Usando clip de ambiente: '{clipAmb.name}'");
        }

        _sourceAmbiente = CrearSource("AudioAmbienteRefineria", clipAmb,
            volumenAmbiente, loop: true, espacial: ambienteEspacial);

        // ── Alarma ────────────────────────────────────────────────────────────
        AudioClip clipAlm = clipAlarmaFuga;
        if (clipAlm == null)
        {
            _clipAlarmaProcedural = GenerarAlarmaProcedural(duracionSegundos: 2f);
            clipAlm = _clipAlarmaProcedural;
            Debug.Log("[SistemaAudioRefineria] Usando alarma procedural de respaldo. " +
                      "Asigna 'Clip Alarma Fuga' en el Inspector para usar tu propio audio.");
        }
        else
        {
            Debug.Log($"[SistemaAudioRefineria] ✔ Usando clip de alarma: '{clipAlm.name}'");
        }

        _sourceAlarma = CrearSource("AudioAlarmaFuga", clipAlm,
            volumenAlarma, loop: true, espacial: alarmaEspacial);
    }

    // ── Generadores de respaldo ────────────────────────────────────────────────

    private AudioClip GenerarAmbienteProcedural(float duracionSegundos)
    {
        int n = Mathf.RoundToInt(SampleRate * duracionSegundos);
        float[] d = new float[n];
        float f0 = frecuenciaAmbienteProcedural;

        for (int i = 0; i < n; i++)
        {
            float t = (float)i / SampleRate;
            float zumbido = Mathf.Sin(2f * Mathf.PI * f0       * t) * 0.50f
                          + Mathf.Sin(2f * Mathf.PI * f0 * 2f  * t) * 0.25f
                          + Mathf.Sin(2f * Mathf.PI * f0 * 3f  * t) * 0.10f;
            float ruido   = (UnityEngine.Random.value * 2f - 1f) * 0.08f;
            float pulso   = Mathf.Pow(Mathf.Abs(Mathf.Sin(Mathf.PI * 0.5f * t)), 8f) * 0.12f;
            d[i] = Mathf.Clamp(zumbido + ruido + pulso, -1f, 1f);
        }
        Normalizar(d, 0.7f);

        var clip = AudioClip.Create("AmbienteProcedural", n, 1, SampleRate, false);
        clip.SetData(d, 0);
        return clip;
    }

    private AudioClip GenerarAlarmaProcedural(float duracionSegundos)
    {
        int n = Mathf.RoundToInt(SampleRate * duracionSegundos);
        float[] d = new float[n];
        float fAlta = frecuenciaAltaAlarmaProcedural;
        float fBaja = frecuenciaBajaAlarmaProcedural;
        float vel   = velocidadPulsoAlarmaProcedural;

        for (int i = 0; i < n; i++)
        {
            float t       = (float)i / SampleRate;
            float lfo     = (Mathf.Sin(Mathf.PI * vel * t) + 1f) / 2f;
            float freq    = Mathf.Lerp(fBaja, fAlta, lfo);
            float tono    = Mathf.Sin(2f * Mathf.PI * freq * t);
            float dist    = Mathf.Sign(tono) * Mathf.Pow(Mathf.Abs(tono), 0.6f);
            d[i] = Mathf.Clamp(dist * Mathf.Lerp(0.3f, 1f, lfo), -1f, 1f);
        }
        Normalizar(d, 0.85f);

        var clip = AudioClip.Create("AlarmaProcedural", n, 1, SampleRate, false);
        clip.SetData(d, 0);
        return clip;
    }

    // ── Helpers ────────────────────────────────────────────────────────────────

    private AudioSource CrearSource(string nombre, AudioClip clip,
        float volumen, bool loop, bool espacial)
    {
        var go = new GameObject(nombre);
        go.transform.SetParent(transform);

        var src          = go.AddComponent<AudioSource>();
        src.clip         = clip;
        src.volume       = volumen;
        src.loop         = loop;
        src.spatialBlend = espacial ? 1f : 0f;
        src.playOnAwake  = false;
        src.priority     = espacial ? 128 : 64;
        return src;
    }

    private static void Normalizar(float[] buffer, float pico)
    {
        float max = 0f;
        foreach (var s in buffer) { float a = Mathf.Abs(s); if (a > max) max = a; }
        if (max < 0.0001f) return;
        float f = pico / max;
        for (int i = 0; i < buffer.Length; i++) buffer[i] *= f;
    }

    // ── Validación en el Editor ────────────────────────────────────────────────

#if UNITY_EDITOR
    private void OnValidate()
    {
        if (clipAmbienteRefineria == null)
            Debug.Log("[SistemaAudioRefineria] 'Clip Ambiente Refineria' vacío → se usará sonido procedural.", this);

        if (clipAlarmaFuga == null)
            Debug.Log("[SistemaAudioRefineria] 'Clip Alarma Fuga' vacío → se usará alarma procedural.", this);
    }
#endif
}
