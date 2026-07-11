using System.Collections;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Tipo de objeto interactuable.
/// </summary>
public enum TipoInteractuable
{
    Mascarilla,
    ValvulaDeCierre
}

/// <summary>
/// Gestiona la interacción del jugador con objetos de la escena (mascarilla y válvula).
/// Se suscribe a los eventos de GasEmergencyManager para reaccionar sin hacer polling.
///
/// Requiere un Collider marcado como Trigger para detectar la proximidad del jugador.
/// </summary>
[RequireComponent(typeof(Collider))]
public class InteractableItem : MonoBehaviour
{
    // ── Inspector: Configuración general ──────────────────────────────────────

    [Header("Configuración")]
    [Tooltip("Tipo de objeto: Mascarilla o Válvula de Cierre.")]
    [SerializeField] private TipoInteractuable tipo;

    [Tooltip("Tag del jugador (debe coincidir con el tag de Unity).")]
    [SerializeField] private string tagJugador = "Player";

    [Tooltip("Tecla de interacción.")]
    [SerializeField] private KeyCode teclaInteractuar = KeyCode.E;

    // ── Inspector: UI de proximidad ────────────────────────────────────────────

    [Header("UI de Proximidad")]
    [Tooltip("Panel raíz que se activa al acercarse.")]
    [SerializeField] private GameObject promptInteractuarUI;

    [Tooltip("Componente Image dentro del prompt donde se cambia el Sprite.")]
    [SerializeField] private Image imagenPrompt;

    [Tooltip("Sprite que aparece cuando hay una emergencia activa y se puede usar este objeto.")]
    [SerializeField] private Sprite spritePromptActivo;

    [Tooltip("Sprite que aparece cuando no hay emergencia (ej: 'Válvula cerrada – Sistema normal').")]
    [SerializeField] private Sprite spritePromptInactivo;

    [Tooltip("Panel o Imagen de advertencia que se activará (ej: '¡Ponte la mascarilla primero!').")]
    [SerializeField] private GameObject promptAdvertenciaUI;

    [Tooltip("Duración en segundos del mensaje de advertencia.")]
    [SerializeField][Min(0.5f)] private float duracionAdvertencia = 3f;

    [Header("Ayuda Visual (Parpadeo)")]
    [Tooltip("Un objeto opcional (ej. una Luz de punto o flecha) que parpadeará. Se apagará al estar cerca.")]
    [SerializeField] private GameObject indicadorAyuda;

    [Tooltip("El MeshRenderer de este objeto para hacer que su material brille (Emission).")]
    [SerializeField] private Renderer rendererParaParpadear;

    [Tooltip("Color del brillo. (Asegúrate de que el material soporte emisión).")]
    [ColorUsage(true, true)]
    [SerializeField] private Color colorParpadeo = Color.yellow;

    // ── Inspector: Específico de la válvula ───────────────────────────────────

    [Header("Válvula (solo si Tipo = ValvulaDeCierre)")]
    [Tooltip("Transform del volante 3D que girará al cerrar la válvula.")]
    [SerializeField] private Transform modeloVolanteValvula;

    [Tooltip("Eje local de rotación del volante (ajusta según tu modelo 3D).")]
    [SerializeField] private Vector3 ejeRotacionLocal = Vector3.forward;

    [Tooltip("Ángulo total en grados que gira el volante al cerrarse.")]
    [SerializeField][Min(1f)] private float anguloRotacion = 360f;

    [Tooltip("Duración en segundos del giro del volante.")]
    [SerializeField][Min(0.1f)] private float duracionGiro = 2f;

    // ── Estado interno ─────────────────────────────────────────────────────────────────

    private bool _jugadorCerca       = false;
    private bool _interactuado       = false;
    private PlayerGasReceiver _jugadorReceiver;
    private Coroutine _corutinaAdvertencia;
    private Material _materialResaltado;

    // Cinemática: se resuelve automáticamente desde el mismo GameObject
    private ValvulaCinematicaController _cinematica;

    // ── Unity Lifecycle ────────────────────────────────────────────────────────

    private void Awake()
    {
        var col = GetComponent<Collider>();
        if (!col.isTrigger)
        {
            col.isTrigger = true;
            Debug.LogWarning("[InteractableItem] El Collider no era Trigger. Se corrigió automáticamente.", this);
        }
    }

    private void Start()
    {
        SetPanelActivo(promptInteractuarUI, false);
        SetPanelActivo(promptAdvertenciaUI, false);

        if (indicadorAyuda != null) 
            indicadorAyuda.SetActive(false);

        if (rendererParaParpadear != null)
        {
            _materialResaltado = rendererParaParpadear.material; // Crea una copia local del material
            _materialResaltado.EnableKeyword("_EMISSION");
        }

        // Obtener la cinemática del mismo GameObject (si existe)
        if (tipo == TipoInteractuable.ValvulaDeCierre)
            _cinematica = GetComponent<ValvulaCinematicaController>();
    }

    private void OnDestroy()
    {
        // Limpiar el material duplicado para evitar memory leaks
        if (_materialResaltado != null)
            Destroy(_materialResaltado);
    }

    private void OnEnable()
    {
        // Suscribirse al evento de cambio de estado para actualizar el sprite reactivamente
        GasEmergencyManager.AlCambiarEstado += OnEstadoEmergenciaCambiado;
    }

    private void OnDisable()
    {
        GasEmergencyManager.AlCambiarEstado -= OnEstadoEmergenciaCambiado;

        // Cancelar coroutines pendientes al desactivarse
        if (_corutinaAdvertencia != null)
        {
            StopCoroutine(_corutinaAdvertencia);
            _corutinaAdvertencia = null;
            SetPanelActivo(promptAdvertenciaUI, false);
        }
    }

    // ── Detección de proximidad ────────────────────────────────────────────────

    private void OnTriggerEnter(Collider other)
    {
        if (_interactuado) return;

        var receiver = other.GetComponentInParent<PlayerGasReceiver>();
        if (receiver == null) return; // Si no tiene el script, no es el jugador

        _jugadorCerca    = true;
        _jugadorReceiver = receiver;

        Debug.Log($"[InteractableItem] Jugador cerca de {tipo}: {_jugadorReceiver.gameObject.name}");

        RefrescarPrompt();
    }

    private void OnTriggerExit(Collider other)
    {
        var receiver = other.GetComponentInParent<PlayerGasReceiver>();
        if (receiver == null) return;

        _jugadorCerca = false;
        SetPanelActivo(promptInteractuarUI, false);

        // Cancelar advertencia al salir del área
        if (_corutinaAdvertencia != null)
        {
            StopCoroutine(_corutinaAdvertencia);
            _corutinaAdvertencia = null;
            SetPanelActivo(promptAdvertenciaUI, false);
        }
    }

    private void Update()
    {
        if (_interactuado) return;

        bool fugaActiva = GasEmergencyManager.Instancia != null
            && GasEmergencyManager.Instancia.FugaActiva;

        // --- 1. Lógica de Parpadeo Visual Inteligente ---
        bool esObjetivoActual = false;
        if (fugaActiva)
        {
            // Solo parpadea si es el objetivo que toca hacer AHORA MISMO
            if (tipo == TipoInteractuable.Mascarilla && !GasEmergencyManager.Instancia.MascarillaEquipada)
                esObjetivoActual = true;
            else if (tipo == TipoInteractuable.ValvulaDeCierre && GasEmergencyManager.Instancia.MascarillaEquipada)
                esObjetivoActual = true;
        }

        if (esObjetivoActual && !_jugadorCerca)
        {
            // Efecto de parpadeo (pulso)
            float pulso = Mathf.PingPong(Time.time * 3f, 1f);

            if (indicadorAyuda != null)
                indicadorAyuda.SetActive(pulso > 0.5f); // Parpadea encendiendo y apagando

            if (_materialResaltado != null)
                _materialResaltado.SetColor("_EmissionColor", colorParpadeo * pulso);
        }
        else
        {
            // Apagar luces si ya estamos cerca, interactuamos, o no es el objetivo
            if (indicadorAyuda != null && indicadorAyuda.activeSelf)
                indicadorAyuda.SetActive(false);

            if (_materialResaltado != null)
                _materialResaltado.SetColor("_EmissionColor", Color.black);
        }

        // --- 2. Lógica de Interacción ---
        if (!_jugadorCerca) return;

        // Solo permite interactuar si hay una emergencia activa
        if (fugaActiva && Input.GetKeyDown(teclaInteractuar))
        {
            RealizarInteraccion();
        }
    }

    // ── Reacción a eventos del GasEmergencyManager ────────────────────────────

    private void OnEstadoEmergenciaCambiado(EstadoEmergencia nuevoEstado)
    {
        // Actualizar el sprite si el jugador ya está en el área de interacción
        if (_jugadorCerca && !_interactuado)
        {
            RefrescarPrompt();
        }
    }

    // ── Lógica de interacción ──────────────────────────────────────────────────

    private void RealizarInteraccion()
    {
        if (GasEmergencyManager.Instancia == null)
        {
            Debug.LogWarning("[InteractableItem] GasEmergencyManager no encontrado en la escena.");
            return;
        }

        switch (tipo)
        {
            case TipoInteractuable.Mascarilla:
                RealizarInteraccionMascarilla();
                break;

            case TipoInteractuable.ValvulaDeCierre:
                RealizarInteraccionValvula();
                break;
        }
    }

    private void RealizarInteraccionMascarilla()
    {
        _interactuado = true;
        GasEmergencyManager.Instancia.EquiparMascarilla(_jugadorReceiver);
        SetPanelActivo(promptInteractuarUI, false);

        // Desaparecer el objeto físico de la mascarilla (el jugador la "recogió")
        gameObject.SetActive(false);
    }

    private void RealizarInteraccionValvula()
    {
        if (!GasEmergencyManager.Instancia.MascarillaEquipada)
        {
            // El jugador no tiene mascarilla: mostrar advertencia
            if (_corutinaAdvertencia != null) StopCoroutine(_corutinaAdvertencia);
            _corutinaAdvertencia = StartCoroutine(MostrarAdvertencia());
            return;
        }

        // El jugador tiene la mascarilla: activar el giro y cerrar la válvula
        _interactuado = true;
        SetPanelActivo(promptInteractuarUI, false);

        if (modeloVolanteValvula != null)
            StartCoroutine(GirarYCerrarValvula());
        else
            GasEmergencyManager.Instancia.IntentarCerrarValvula();
    }

    // ── Coroutines ─────────────────────────────────────────────────────────────

    private IEnumerator MostrarAdvertencia()
    {
        SetPanelActivo(promptAdvertenciaUI, true);
        yield return new WaitForSeconds(duracionAdvertencia);
        SetPanelActivo(promptAdvertenciaUI, false);
        _corutinaAdvertencia = null;
    }

    private IEnumerator GirarYCerrarValvula()
    {
        float tiempoTranscurrido  = 0f;
        Quaternion rotInicial     = modeloVolanteValvula.localRotation;
        Vector3 ejeNormalizado    = ejeRotacionLocal.normalized;

        Debug.Log("[InteractableItem] Iniciando animación de cierre de válvula.");

        // ── Lanzar la cinemática de cámara ──────────────────────────────────
        if (_cinematica != null)
            _cinematica.IniciarCinematica(duracionGiro);

        while (tiempoTranscurrido < duracionGiro)
        {
            tiempoTranscurrido += Time.deltaTime;
            float t             = Mathf.Clamp01(tiempoTranscurrido / duracionGiro);
            float anguloActual  = t * anguloRotacion;
            modeloVolanteValvula.localRotation = rotInicial
                * Quaternion.AngleAxis(anguloActual, ejeNormalizado);
            yield return null;
        }

        // Snap al ángulo final exacto para evitar drift
        modeloVolanteValvula.localRotation = rotInicial
            * Quaternion.AngleAxis(anguloRotacion, ejeNormalizado);

        // Notificar al manager que la válvula fue cerrada
        GasEmergencyManager.Instancia.IntentarCerrarValvula();
    }

    // ── UI Helpers ─────────────────────────────────────────────────────────────

    private void RefrescarPrompt()
    {
        bool fugaActiva = GasEmergencyManager.Instancia != null
            && GasEmergencyManager.Instancia.FugaActiva;

        SetPanelActivo(promptInteractuarUI, true);

        if (imagenPrompt == null) return;

        Sprite spriteDestino = fugaActiva ? spritePromptActivo : spritePromptInactivo;

        if (spriteDestino != null)
        {
            imagenPrompt.sprite = spriteDestino;
        }
        else if (!fugaActiva)
        {
            // Sin sprite inactivo asignado: ocultar el prompt cuando no hay emergencia
            SetPanelActivo(promptInteractuarUI, false);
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
        if (tipo == TipoInteractuable.ValvulaDeCierre && modeloVolanteValvula == null)
            Debug.LogWarning("[InteractableItem] Válvula sin 'Modelo Volante Valvula' asignado.", this);

        if (imagenPrompt == null)
            Debug.LogWarning("[InteractableItem] Falta asignar 'Imagen Prompt'.", this);
    }
#endif
}
