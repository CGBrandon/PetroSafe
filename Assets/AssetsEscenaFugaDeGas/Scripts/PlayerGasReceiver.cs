using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Gestiona el estado de toxicidad del jugador por exposición a gas.
/// Es un componente independiente que no sabe nada del GasEmergencyManager.
/// </summary>
[RequireComponent(typeof(CharacterController))]
public class PlayerGasReceiver : MonoBehaviour
{
    // ── Inspector ──────────────────────────────────────────────────────────────

    [Header("Toxicidad")]
    [Min(0.01f)]
    [Tooltip("Nivel máximo de toxicidad antes de que el jugador colapse.")]
    [SerializeField] private float maxToxicidad = 100f;

    [Min(0f)]
    [Tooltip("Unidades de toxicidad que se recuperan por segundo en aire limpio o con mascarilla.")]
    [SerializeField] private float velocidadRecuperacion = 10f;

    [Header("Equipamiento")]
    [Tooltip("Estado inicial de la mascarilla. Normalmente false.")]
    [SerializeField] private bool tieneMascarilla = false;

    [Tooltip("Objeto 3D de la mascarilla anclado al hueso 'Head' del personaje.")]
    [SerializeField] private GameObject mascarillaVisualPersonaje;

    [Header("Eventos")]
    [Tooltip("Se invoca con el porcentaje de toxicidad (0-1) cada vez que cambia.")]
    public UnityEvent<float> alCambiarToxicidad;

    [Tooltip("Se invoca con el porcentaje de SALUD (1-0) cada vez que cambia. Usal para el slider de vida.")]
    public UnityEvent<float> alCambiarSalud;

    [Tooltip("Se invoca cuando el jugador colapsa por inhalación de gas.")]
    public UnityEvent alColapsarPorGas;

    // ── Estado interno ─────────────────────────────────────────────────────────

    private float _toxicidadActual = 0f;
    private bool  _estaExpuesto    = false;
    private float _dañoPorSegundo  = 0f;
    private bool  _colapsado       = false;

    private CharacterController _controller;

    // ── Propiedades públicas ───────────────────────────────────────────────────

    /// <summary>Porcentaje de toxicidad actual entre 0 y 1.</summary>
    public float PorcentajeToxicidad => maxToxicidad > 0f
        ? Mathf.Clamp01(_toxicidadActual / maxToxicidad)
        : 0f;

    /// <summary>Indica si el jugador tiene la mascarilla equipada.</summary>
    public bool TieneMascarilla
    {
        get => tieneMascarilla;
        set
        {
            if (tieneMascarilla == value) return;
            tieneMascarilla = value;
            if (mascarillaVisualPersonaje != null)
                mascarillaVisualPersonaje.SetActive(value);
        }
    }

    // ── Unity Lifecycle ────────────────────────────────────────────────────────

    private void Awake()
    {
        _controller = GetComponent<CharacterController>();
    }

    private void Start()
    {
        // Sincronizar el visual de la mascarilla con el estado inicial serializado
        if (mascarillaVisualPersonaje != null)
            mascarillaVisualPersonaje.SetActive(tieneMascarilla);
    }

    private void Update()
    {
        if (_colapsado) return;

        // Solo acumula toxicidad si está expuesto Y sin protección
        bool acumulando = _estaExpuesto && !tieneMascarilla;

        if (acumulando)
        {
            AplicarCambioToxicidad(_dañoPorSegundo * Time.deltaTime);
        }
        else if (_toxicidadActual > 0f)
        {
            // Recuperación gradual cuando está protegido o en aire limpio
            AplicarCambioToxicidad(-velocidadRecuperacion * Time.deltaTime);
        }
    }

    // ── API Pública ────────────────────────────────────────────────────────────

    /// <summary>
    /// Indica al componente si el jugador está actualmente en una zona de gas tóxico.
    /// </summary>
    /// <param name="expuesto">True si está en la zona, false si salió.</param>
    /// <param name="dañoPorSegundo">Unidades de toxicidad por segundo (ignorado si expuesto=false).</param>
    public void SetExposicionGas(bool expuesto, float dañoPorSegundo = 0f)
    {
        _estaExpuesto   = expuesto;
        _dañoPorSegundo = expuesto ? Mathf.Max(0f, dañoPorSegundo) : 0f;
    }

    /// <summary>
    /// Reinicia al jugador a su estado inicial (útil para reiniciar la escena).
    /// </summary>
    public void Reiniciar()
    {
        _toxicidadActual = 0f;
        _estaExpuesto    = false;
        _dañoPorSegundo  = 0f;
        _colapsado       = false;

        if (_controller != null) _controller.enabled = true;

        alCambiarToxicidad?.Invoke(0f);
        alCambiarSalud?.Invoke(1f);   // Salud al 100% al reiniciar
    }

    // ── Lógica interna ─────────────────────────────────────────────────────────

    private void AplicarCambioToxicidad(float delta)
    {
        float nuevaToxicidad = Mathf.Clamp(_toxicidadActual + delta, 0f, maxToxicidad);

        if (Mathf.Approximately(nuevaToxicidad, _toxicidadActual)) return;

        _toxicidadActual = nuevaToxicidad;
        alCambiarToxicidad?.Invoke(PorcentajeToxicidad);
        alCambiarSalud?.Invoke(1f - PorcentajeToxicidad);  // Salud = inverso de toxicidad

        if (_toxicidadActual >= maxToxicidad && !_colapsado)
        {
            Colapsar();
        }
    }

    private void Colapsar()
    {
        _colapsado = true;
        Debug.LogWarning("[PlayerGasReceiver] El jugador ha colapsado por inhalación de gas.");

        // Desactiva el movimiento
        if (_controller != null) _controller.enabled = false;

        alColapsarPorGas?.Invoke();
    }
}
