using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Estados posibles de la emergencia de gas.
/// </summary>
public enum EstadoEmergencia
{
    Normal,       // Sin fuga detectada
    Advertencia,  // Fuga detectada, esperando delay antes de activar el gas
    FugaActiva,   // Gas saliendo, misión en curso
    Completado,   // Válvula cerrada, zona asegurada
    Fracasado     // El jugador colapsó por intoxicación
}

/// <summary>
/// Cerebro central de la emergencia de fuga de gas.
/// Actúa como un Singleton que emite eventos de C# para desacoplar
/// a los demás componentes (InteractableItem, UI, etc.).
///
/// Coloca este script en el objeto que tenga el Collider de la zona de riesgo.
/// </summary>
[RequireComponent(typeof(Collider))]
public class GasEmergencyManager : MonoBehaviour
{
    // ── Singleton ──────────────────────────────────────────────────────────────

    public static GasEmergencyManager Instancia { get; private set; }

    // ── Eventos de C# (suscripción sin acoplamiento duro) ─────────────────────

    /// <summary>Se invoca cada vez que el estado de la emergencia cambia.</summary>
    public static event Action<EstadoEmergencia> AlCambiarEstado;

    /// <summary>Se invoca cuando el jugador equipa la mascarilla.</summary>
    public static event Action AlEquiparMascarilla;

    /// <summary>Se invoca cuando la válvula se cierra y la fuga se detiene.</summary>
    public static event Action AlCerrarValvula;

    // ── Inspector: Configuración física ───────────────────────────────────────

    [Header("Partículas y Audio")]
    [Tooltip("Sistemas de partículas de gas en las tuberías afectadas.")]
    [SerializeField] private ParticleSystem[] particulasGas;

    [Tooltip("AudioSource con el sonido de gas a presión (archivo FugaDeGas.mp3).")]
    [SerializeField] private AudioSource sonidoFuga;

    [Tooltip("(Opcional) Componente SistemaAudioRefineria para el ambiente y la alarma. " +
             "Si no se asigna, se buscará automáticamente en la escena.")]
    [SerializeField] private SistemaAudioRefineria generadorSonidos;

    [Header("Control del Jugador")]
    [Tooltip("Script ThirdPersonController del jugador. " +
             "Se deshabilitará al completar o fallar la misión para bloquear el movimiento. " +
             "Si lo dejas vacío, se buscará automáticamente en la escena.")]
    [SerializeField] private StarterAssets.ThirdPersonController controladorJugador;

    [Header("Parámetros de la Emergencia")]
    [Min(0f)]
    [Tooltip("Segundos que transcurren entre el aviso y la activación real del gas.")]
    [SerializeField] private float delayActivacionFuga = 3f;

    [Min(0f)]
    [Tooltip("Unidades de toxicidad por segundo aplicadas al jugador dentro de la zona.")]
    [SerializeField] private float toxicidadPorSegundo = 15f;

    [Tooltip("Tag del jugador (debe coincidir con el tag de Unity).")]
    [SerializeField] private string tagJugador = "Player";

    [Header("UI — Paneles")]
    [Tooltip("Panel que aparece de inmediato al cruzar la zona (antes del delay).")]
    [SerializeField] private GameObject panelAdvertenciaInicialUI;

    [Tooltip("Panel de misión activa con la lista de objetivos.")]
    [SerializeField] private GameObject panelMisionUI;

    [Tooltip("Panel de misión completada (aparece al cerrar la válvula).")]
    [SerializeField] private GameObject panelExitoUI;

    [Min(0f)]
    [Tooltip("Segundos de espera antes de que aparezca el panel de éxito.")]
    [SerializeField] private float delayPanelExito = 2f;

    [Min(0.1f)]
    [Tooltip("Duración en segundos del efecto de desvanecido (fade-in) del panel de éxito.")]
    [SerializeField] private float duracionFadeExito = 1f;

    [Header("UI — Panel Fracaso")]
    [Tooltip("Panel de misión fracasada (aparece cuando el jugador colapsa por intoxicación).")]
    [SerializeField] private GameObject panelFracasoUI;

    [Min(0f)]
    [Tooltip("Segundos de espera antes de que aparezca el panel de fracaso.")]
    [SerializeField] private float delayPanelFracaso = 1.5f;

    [Min(0.1f)]
    [Tooltip("Duración en segundos del fade-in del panel de fracaso.")]
    [SerializeField] private float duracionFadeFracaso = 1f;

    [Header("UI — Slider de Salud del Jugador")]
    [Tooltip("Slider del Canvas que muestra la salud/toxicidad del jugador. \nSe actualizará automáticamente: 1 = sano, 0 = colapsado.")]
    [SerializeField] private Slider sliderSaludJugador;
    [Header("UI — Objetivos (Sprites de 2D)")]
    [Tooltip("Componente Image para el objetivo de la mascarilla.")]
    [SerializeField] private Image imagenObjetivoMascarilla;

    [Tooltip("Sprite del objetivo mascarilla — estado incompleto.")]
    [SerializeField] private Sprite spriteMascarillaIncompleta;

    [Tooltip("Sprite del objetivo mascarilla — completado.")]
    [SerializeField] private Sprite spriteMascarillaCompleta;

    [Space(5)]
    [Tooltip("Componente Image para el objetivo de la válvula.")]
    [SerializeField] private Image imagenObjetivoValvula;

    [Tooltip("Sprite del objetivo válvula — bloqueado (sin mascarilla).")]
    [SerializeField] private Sprite spriteValvulaBloqueada;

    [Tooltip("Sprite del objetivo válvula — disponible (mascarilla puesta).")]
    [SerializeField] private Sprite spriteValvulaActiva;

    [Tooltip("Sprite del objetivo válvula — completado.")]
    [SerializeField] private Sprite spriteValvulaCompleta;

    // ── Estado ─────────────────────────────────────────────────────────────────

    private EstadoEmergencia  _estado          = EstadoEmergencia.Normal;
    private bool               _jugadorEnZona   = false;
    private PlayerGasReceiver  _jugadorReceiver;
    private Coroutine          _corutinaSecuencia;
    private CanvasGroup        _canvasGroupExito;
    private CanvasGroup        _canvasGroupFracaso;

    // Referencias a los AudioSources procedurales (resueltos en Start)
    private AudioSource _sourceAmbiente;
    private AudioSource _sourceAlarma;

    // ── Propiedades de solo lectura ────────────────────────────────────────────

    public EstadoEmergencia Estado => _estado;
    public bool FugaActiva        => _estado == EstadoEmergencia.FugaActiva;
    public bool MascarillaEquipada { get; private set; }

    // ── Unity Lifecycle ────────────────────────────────────────────────────────

    private void Awake()
    {
        if (Instancia != null && Instancia != this)
        {
            Destroy(gameObject);
            return;
        }
        Instancia = this;

        // El collider de la zona de riesgo SIEMPRE debe ser Trigger
        var col = GetComponent<Collider>();
        if (!col.isTrigger)
        {
            col.isTrigger = true;
            Debug.LogWarning("[GasEmergencyManager] El Collider no era Trigger. Se corrigió automáticamente.", this);
        }
    }

    private void Start()
    {
        // Ocultar toda la UI al iniciar
        SetPanelActivo(panelAdvertenciaInicialUI, false);
        SetPanelActivo(panelMisionUI, false);

        // Configurar el panel de éxito con CanvasGroup para el fade-in
        if (panelExitoUI != null)
        {
            // Obtener o añadir automáticamente el CanvasGroup
            _canvasGroupExito = panelExitoUI.GetComponent<CanvasGroup>();
            if (_canvasGroupExito == null)
                _canvasGroupExito = panelExitoUI.AddComponent<CanvasGroup>();

            _canvasGroupExito.alpha          = 0f;
            _canvasGroupExito.interactable   = false;
            _canvasGroupExito.blocksRaycasts = false;
            panelExitoUI.SetActive(true); // Activo pero invisible, listo para el fade
        }

        // Configurar el panel de fracaso con CanvasGroup para el fade-in
        if (panelFracasoUI != null)
        {
            _canvasGroupFracaso = panelFracasoUI.GetComponent<CanvasGroup>();
            if (_canvasGroupFracaso == null)
                _canvasGroupFracaso = panelFracasoUI.AddComponent<CanvasGroup>();

            _canvasGroupFracaso.alpha          = 0f;
            _canvasGroupFracaso.interactable   = false;
            _canvasGroupFracaso.blocksRaycasts = false;
            panelFracasoUI.SetActive(true); // Activo pero invisible
        }

        // Inicializar el slider de salud al máximo (jugador sano)
        if (sliderSaludJugador != null)
        {
            sliderSaludJugador.minValue = 0f;
            sliderSaludJugador.maxValue = 1f;
            sliderSaludJugador.value    = 1f;
        }

        // ── Inicializar sistema de sonidos ────────────────────────────────────
        InicializarSonidos();

        // Detener partículas y sonido de fuga
        StopGasFX();
    }

    /// <summary>
    /// Localiza el generador de sonidos procedurales y guarda referencias
    /// a los AudioSources de ambiente y alarma. Inicia el ambiente inmediatamente.
    /// </summary>
    private void InicializarSonidos()
    {
        // Buscar el generador si no fue asignado manualmente en el Inspector
        if (generadorSonidos == null)
            generadorSonidos = FindObjectOfType<SistemaAudioRefineria>();

        if (generadorSonidos != null)
        {
            _sourceAmbiente = generadorSonidos.SourceAmbiente;
            _sourceAlarma   = generadorSonidos.SourceAlarma;

            // Iniciar ambiente de refinería inmediatamente (siempre suena)
            if (_sourceAmbiente != null && !_sourceAmbiente.isPlaying)
            {
                _sourceAmbiente.Play();
                Debug.Log("[GasEmergencyManager] ♪ Ambiente de refinería iniciado.");
            }
        }
        else
        {
            Debug.LogWarning("[GasEmergencyManager] No se encontró SonidosProceduralesRefineria en la escena. " +
                             "Agrega el script a cualquier GameObject para obtener el ambiente y la alarma.", this);
        }
    }

    private void OnDestroy()
    {
        // Limpiar singleton para no dejar referencias colgantes entre escenas
        if (Instancia == this) Instancia = null;
    }

    // ── Triggers físicos ───────────────────────────────────────────────────────

    private void OnTriggerEnter(Collider other)
    {
        var receiver = other.GetComponentInParent<PlayerGasReceiver>();
        if (receiver == null) return; // Si no tiene el script, no es el jugador

        _jugadorEnZona   = true;
        _jugadorReceiver = receiver;

        Debug.Log($"[GasEmergencyManager] Jugador entró en la zona: {_jugadorReceiver.gameObject.name}");

        // Suscribirse al colapso del jugador (una sola vez)
        _jugadorReceiver.alColapsarPorGas.RemoveListener(OnJugadorColapso);
        _jugadorReceiver.alColapsarPorGas.AddListener(OnJugadorColapso);

        // Conectar el slider de salud al evento de toxicidad del jugador
        if (sliderSaludJugador != null)
        {
            _jugadorReceiver.alCambiarSalud.RemoveListener(OnCambiarSaludJugador);
            _jugadorReceiver.alCambiarSalud.AddListener(OnCambiarSaludJugador);
        }

        // Iniciar la secuencia solo una vez
        if (_estado == EstadoEmergencia.Normal)
            _corutinaSecuencia = StartCoroutine(SecuenciaEmergencia());
    }

    private void OnTriggerStay(Collider other)
    {
        var receiver = other.GetComponentInParent<PlayerGasReceiver>();
        if (receiver == null) return;

        // Si la fuga está activa y el jugador sigue aquí, aseguramos que reciba daño continuamente
        if (_estado == EstadoEmergencia.FugaActiva)
        {
            receiver.SetExposicionGas(true, toxicidadPorSegundo);
        }
    }

    private void OnTriggerExit(Collider other)
    {
        var receiver = other.GetComponentInParent<PlayerGasReceiver>();
        if (receiver == null) return;

        _jugadorEnZona = false;
        receiver.SetExposicionGas(false);
        Debug.Log("[GasEmergencyManager] Jugador salió de la zona.");
    }

    // ── Secuencia de emergencia ────────────────────────────────────────────────

    private IEnumerator SecuenciaEmergencia()
    {
        CambiarEstado(EstadoEmergencia.Advertencia);

        // — Paso 1: Mostrar aviso de peligro inmediatamente
        SetPanelActivo(panelAdvertenciaInicialUI, true);

        // — Paso 2: Esperar delay
        yield return new WaitForSeconds(delayActivacionFuga);

        // — Paso 3: Activar el gas físicamente
        CambiarEstado(EstadoEmergencia.FugaActiva);
        SetPanelActivo(panelAdvertenciaInicialUI, false);
        SetPanelActivo(panelMisionUI, true);

        PlayGasFX();

        // Si el jugador se quedó dentro, comienza la intoxicación
        if (_jugadorEnZona)
            _jugadorReceiver?.SetExposicionGas(true, toxicidadPorSegundo);

        ActualizarSpritesObjetivos();
    }

    // ── API Pública ────────────────────────────────────────────────────────────

    /// <summary>
    /// Registra que el jugador ha equipado la mascarilla.
    /// Solo tiene efecto durante la emergencia activa.
    /// </summary>
    public void EquiparMascarilla(PlayerGasReceiver jugador)
    {
        if (_estado != EstadoEmergencia.FugaActiva || MascarillaEquipada) return;

        MascarillaEquipada = true;

        if (jugador != null)
            jugador.TieneMascarilla = true;

        AlEquiparMascarilla?.Invoke();
        ActualizarSpritesObjetivos();
        Debug.Log("[GasEmergencyManager] Mascarilla equipada. Jugador protegido.");
    }

    /// <summary>
    /// Cierra la válvula y detiene la fuga.
    /// Requiere que la mascarilla esté equipada.
    /// </summary>
    /// <returns>True si el cierre fue exitoso.</returns>
    public bool IntentarCerrarValvula()
    {
        if (_estado != EstadoEmergencia.FugaActiva || !MascarillaEquipada) return false;

        CambiarEstado(EstadoEmergencia.Completado);

        // Detener gas
        StopGasFX();
        _jugadorReceiver?.SetExposicionGas(false);

        // Actualizar UI
        ActualizarSpritesObjetivos();
        SetPanelActivo(panelMisionUI, false);

        // Bloquear controles del jugador y liberar el cursor
        DeshabilitarControlJugador();

        // Mostrar el panel de éxito con delay y fade-in
        StartCoroutine(MostrarExitoConFade());

        AlCerrarValvula?.Invoke();
        Debug.Log("[GasEmergencyManager] Válvula cerrada. Emergencia resuelta.");
        return true;
    }

    /// <summary>
    /// Espera el delay configurado y luego hace un fade-in del panel de éxito.
    /// </summary>
    private IEnumerator MostrarExitoConFade()
    {
        if (_canvasGroupExito == null) yield break;

        // — Paso 1: Esperar el delay antes de empezar a aparecer
        yield return new WaitForSeconds(delayPanelExito);

        // — Paso 2: Fade-in progresivo
        float tiempoTranscurrido = 0f;

        while (tiempoTranscurrido < duracionFadeExito)
        {
            tiempoTranscurrido          += Time.deltaTime;
            _canvasGroupExito.alpha      = Mathf.Clamp01(tiempoTranscurrido / duracionFadeExito);
            yield return null;
        }

        // — Snap final para garantizar alpha exactamente en 1
        _canvasGroupExito.alpha          = 1f;
        _canvasGroupExito.interactable   = true;
        _canvasGroupExito.blocksRaycasts = true;
    }

    // ── Manejo del colapso y salud del jugador ─────────────────────────────────

    /// <summary>
    /// Se invoca cuando el jugador colapsa por inhalación de gas.
    /// </summary>
    private void OnJugadorColapso()
    {
        if (_estado != EstadoEmergencia.FugaActiva) return;

        Debug.LogWarning("[GasEmergencyManager] El jugador colapsó. Misión fracasada.");
        CambiarEstado(EstadoEmergencia.Fracasado);

        // Detener el gas: el jugador ya no puede reaccionar
        StopGasFX();

        // Ocultar la UI de misión
        SetPanelActivo(panelMisionUI, false);

        // Bloquear controles del jugador y liberar el cursor
        DeshabilitarControlJugador();

        StartCoroutine(MostrarFracasoConFade());
    }

    /// <summary>
    /// Recibe el porcentaje de salud (0-1) del jugador y actualiza el slider.
    /// </summary>
    private void OnCambiarSaludJugador(float porcentajeSalud)
    {
        if (sliderSaludJugador != null)
            sliderSaludJugador.value = porcentajeSalud;
    }

    /// <summary>
    /// Espera el delay configurado y luego hace un fade-in del panel de fracaso.
    /// </summary>
    private IEnumerator MostrarFracasoConFade()
    {
        if (_canvasGroupFracaso == null) yield break;

        // — Paso 1: Esperar el delay
        yield return new WaitForSeconds(delayPanelFracaso);

        // — Paso 2: Fade-in progresivo
        float tiempoTranscurrido = 0f;

        while (tiempoTranscurrido < duracionFadeFracaso)
        {
            tiempoTranscurrido               += Time.deltaTime;
            _canvasGroupFracaso.alpha         = Mathf.Clamp01(tiempoTranscurrido / duracionFadeFracaso);
            yield return null;
        }

        // — Snap final
        _canvasGroupFracaso.alpha             = 1f;
        _canvasGroupFracaso.interactable      = true;
        _canvasGroupFracaso.blocksRaycasts    = true;
    }

    // ── Helpers privados ───────────────────────────────────────────────────────

    private void CambiarEstado(EstadoEmergencia nuevoEstado)
    {
        if (_estado == nuevoEstado) return;
        _estado = nuevoEstado;
        AlCambiarEstado?.Invoke(_estado);
        Debug.Log($"[GasEmergencyManager] Estado → {_estado}");
    }

    /// <summary>
    /// Deshabilita el ThirdPersonController para bloquear el movimiento y la cámara.
    /// Busca la referencia automáticamente si no fue asignada en el Inspector.
    /// </summary>
    private void DeshabilitarControlJugador()
    {
        // Auto-buscar si no está asignado
        if (controladorJugador == null)
            controladorJugador = FindObjectOfType<StarterAssets.ThirdPersonController>();

        if (controladorJugador != null)
        {
            controladorJugador.enabled = false;
            Debug.Log("[GasEmergencyManager] 🔒 ThirdPersonController deshabilitado.");
        }
        else
        {
            Debug.LogWarning("[GasEmergencyManager] No se encontró ThirdPersonController. " +
                             "Asígnalo en el Inspector del GasEmergencyManager.", this);
        }

        // Liberar y mostrar el cursor
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible   = true;
    }

    private void PlayGasFX()
    {
        foreach (var ps in particulasGas)
            if (ps != null) ps.Play();

        // Sonido de fuga (archivo FugaDeGas.mp3)
        if (sonidoFuga != null && !sonidoFuga.isPlaying)
            sonidoFuga.Play();

        // Alarma de emergencia (procedural)
        if (_sourceAlarma != null && !_sourceAlarma.isPlaying)
        {
            _sourceAlarma.Play();
            Debug.Log("[GasEmergencyManager] 🚨 Alarma de emergencia activada.");
        }
    }

    private void StopGasFX()
    {
        foreach (var ps in particulasGas)
            if (ps != null) ps.Stop();

        // Detener fuga
        if (sonidoFuga != null && sonidoFuga.isPlaying)
            sonidoFuga.Stop();

        // Detener alarma
        if (_sourceAlarma != null && _sourceAlarma.isPlaying)
        {
            _sourceAlarma.Stop();
            Debug.Log("[GasEmergencyManager] 🔇 Alarma de emergencia detenida.");
        }
    }

    private void ActualizarSpritesObjetivos()
    {
        if (imagenObjetivoMascarilla != null)
        {
            imagenObjetivoMascarilla.sprite = MascarillaEquipada
                ? spriteMascarillaCompleta
                : spriteMascarillaIncompleta;
        }

        if (imagenObjetivoValvula != null)
        {
            if (_estado == EstadoEmergencia.Completado)
                imagenObjetivoValvula.sprite = spriteValvulaCompleta;
            else if (MascarillaEquipada)
                imagenObjetivoValvula.sprite = spriteValvulaActiva;
            else
                imagenObjetivoValvula.sprite = spriteValvulaBloqueada;
        }
    }

    private static void SetPanelActivo(GameObject panel, bool activo)
    {
        if (panel != null) panel.SetActive(activo);
    }

    // ── Validación en el Editor ────────────────────────────────────────────────

#if UNITY_EDITOR
    private void OnValidate()
    {
        if (particulasGas == null || particulasGas.Length == 0)
            Debug.LogWarning("[GasEmergencyManager] No hay partículas de gas asignadas.", this);

        if (panelMisionUI == null)
            Debug.LogWarning("[GasEmergencyManager] Falta asignar 'Panel Mision UI'.", this);

        if (panelExitoUI == null)
            Debug.LogWarning("[GasEmergencyManager] Falta asignar 'Panel Exito UI'.", this);

        if (panelFracasoUI == null)
            Debug.LogWarning("[GasEmergencyManager] Falta asignar 'Panel Fracaso UI'.", this);
    }
#endif
}
