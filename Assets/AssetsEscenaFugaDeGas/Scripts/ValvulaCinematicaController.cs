using System.Collections;
using UnityEngine;

/// <summary>
/// Controla la secuencia cinemática cuando el jugador cierra la válvula.
/// 
/// CONFIGURACIÓN EN EL INSPECTOR:
/// 1. Coloca este script en el mismo GameObject de la válvula (junto a InteractableItem).
/// 2. Asigna la referencia al ThirdPersonController del jugador.
/// 3. Ajusta el cameraOffset para posicionar la cámara cinemática
///    (relativo al Transform de este GameObject, es decir, la válvula).
/// </summary>
public class ValvulaCinematicaController : MonoBehaviour
{
    // ── Inspector ──────────────────────────────────────────────────────────────

    [Header("Referencias")]
    [Tooltip("El script ThirdPersonController del personaje jugador.")]
    [SerializeField] private StarterAssets.ThirdPersonController controladorJugador;

    [Tooltip("El Transform del volante de la válvula (mismo que InteractableItem usa).")]
    [SerializeField] private Transform modeloVolante;

    [Header("Posición de la Cámara Cinemática")]
    [Tooltip("Offset en espacio LOCAL de la válvula para posicionar la cámara. " +
             "Por defecto: (0, 1.5, -1.2) — un poco arriba y atrás del volante.")]
    [SerializeField] private Vector3 cameraOffset = new Vector3(0f, 1.5f, -1.2f);

    [Tooltip("Punto al que mira la cámara, en espacio LOCAL de la válvula. " +
             "Por defecto: (0, 0.8, 0) — el centro del volante.")]
    [SerializeField] private Vector3 lookAtOffset = new Vector3(0f, 0.8f, 0f);

    [Header("Tiempos de la Cinemática")]
    [Tooltip("Segundos que tarda la cámara en acercarse al volante.")]
    [Min(0.1f)]
    [SerializeField] private float duracionEntrada = 0.8f;

    [Tooltip("Segundos que tarda la cámara en volver a su posición original.")]
    [Min(0.1f)]
    [SerializeField] private float duracionSalida = 1.0f;

    [Tooltip("Curva de suavizado para la transición (deja la curva por defecto si no estás seguro).")]
    [SerializeField] private AnimationCurve curvaSuavizado = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);

    // ── Estado interno ─────────────────────────────────────────────────────────

    private bool _cinematicaActiva = false;

    // ── API Pública ────────────────────────────────────────────────────────────

    /// <summary>
    /// Inicia la secuencia cinemática. Llamado desde InteractableItem.
    /// </summary>
    /// <param name="duracionGiro">
    /// La misma duración del giro del volante, para sincronizar la cámara.
    /// </param>
    public void IniciarCinematica(float duracionGiro)
    {
        if (_cinematicaActiva) return;
        _cinematicaActiva = true;
        StartCoroutine(SecuenciaCinematica(duracionGiro));
    }

    // ── Coroutine principal ────────────────────────────────────────────────────

    private IEnumerator SecuenciaCinematica(float duracionGiro)
    {
        // ── 0. Obtener referencias ────────────────────────────────────────────

        // El CinemachineCameraTarget es el objeto que la virtual cam sigue
        GameObject cinemachineTarget = controladorJugador != null
            ? controladorJugador.CinemachineCameraTarget
            : null;

        if (cinemachineTarget == null)
        {
            Debug.LogWarning("[ValvulaCinematicaController] No se encontró el CinemachineCameraTarget. " +
                             "Asigna el ThirdPersonController en el Inspector.", this);
            _cinematicaActiva = false;
            yield break;
        }

        // ── 1. Guardar estado original ────────────────────────────────────────

        Transform targetTransform   = cinemachineTarget.transform;
        Vector3   posOriginal       = targetTransform.position;
        Quaternion rotOriginal      = targetTransform.rotation;

        // ── 2. Calcular posición y orientación cinemáticas ───────────────────

        // Posición "primer plano" en espacio mundo (relativa a la válvula)
        Vector3 posValvula     = transform.position;
        Vector3 posCinematica  = transform.TransformPoint(cameraOffset);
        Vector3 lookAtMundo    = transform.TransformPoint(lookAtOffset);

        // Calculamos la rotación que necesita el CinemachineTarget para que
        // la cámara apunte al volante
        Quaternion rotCinematica = Quaternion.LookRotation(
            (lookAtMundo - posCinematica).normalized,
            Vector3.up
        );

        // ── 3. Deshabilitar control del jugador ───────────────────────────────

        if (controladorJugador != null)
            controladorJugador.enabled = false;

        // ── 4. Transición de ENTRADA (cámara vuela hacia el volante) ──────────

        float t = 0f;
        while (t < duracionEntrada)
        {
            t += Time.deltaTime;
            float progreso = curvaSuavizado.Evaluate(Mathf.Clamp01(t / duracionEntrada));

            targetTransform.position = Vector3.Lerp(posOriginal,      posCinematica, progreso);
            targetTransform.rotation = Quaternion.Slerp(rotOriginal,  rotCinematica, progreso);
            yield return null;
        }

        // Snap exacto al final de la entrada
        targetTransform.position = posCinematica;
        targetTransform.rotation = rotCinematica;

        // ── 5. Esperar mientras el volante gira ───────────────────────────────

        // Restamos el tiempo de la entrada porque ya pasó parte del giro
        float tiempoEspera = Mathf.Max(0f, duracionGiro - duracionEntrada);
        yield return new WaitForSeconds(tiempoEspera);

        // ── 6. Transición de SALIDA (cámara regresa a su posición) ───────────

        // Tomamos la posición actual del jugador como "nueva" posición original
        // (el jugador puede haber movido la cámara antes de interactuar,
        //  pero reactivaremos el control después, así que solo necesitamos
        //  volver a una posición razonable)
        Vector3    posFinOrigen = posOriginal;
        Quaternion rotFinOrigen = rotOriginal;

        t = 0f;
        while (t < duracionSalida)
        {
            t += Time.deltaTime;
            float progreso = curvaSuavizado.Evaluate(Mathf.Clamp01(t / duracionSalida));

            targetTransform.position = Vector3.Lerp(posCinematica, posFinOrigen, progreso);
            targetTransform.rotation = Quaternion.Slerp(rotCinematica, rotFinOrigen, progreso);
            yield return null;
        }

        // ── 7. Restaurar estado original ──────────────────────────────────────

        targetTransform.position = posFinOrigen;
        targetTransform.rotation = rotFinOrigen;

        // Solo reactivar el control si la misión NO terminó.
        // Si la válvula fue cerrada, GasEmergencyManager ya deshabilitó el controlador
        // de forma permanente (hasta que el jugador reinicie la escena).
        bool misionTerminada = GasEmergencyManager.Instancia != null
            && (GasEmergencyManager.Instancia.Estado == EstadoEmergencia.Completado
             || GasEmergencyManager.Instancia.Estado == EstadoEmergencia.Fracasado);

        if (controladorJugador != null && !misionTerminada)
            controladorJugador.enabled = true;

        _cinematicaActiva = false;
        Debug.Log("[ValvulaCinematicaController] Cinemática completada.");
    }

    // ── Gizmos del Editor ──────────────────────────────────────────────────────

#if UNITY_EDITOR
    private void OnDrawGizmosSelected()
    {
        // Mostrar en la escena la posición de la cámara cinemática
        Vector3 posCinematica = transform.TransformPoint(cameraOffset);
        Vector3 lookAtMundo   = transform.TransformPoint(lookAtOffset);

        Gizmos.color = Color.cyan;
        Gizmos.DrawWireSphere(posCinematica, 0.15f);
        Gizmos.DrawLine(posCinematica, lookAtMundo);

        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(lookAtMundo, 0.1f);

        UnityEditor.Handles.color = Color.cyan;
        UnityEditor.Handles.Label(posCinematica + Vector3.up * 0.2f, "📷 Cámara Cinemática");
        UnityEditor.Handles.Label(lookAtMundo   + Vector3.up * 0.2f, "🎯 Punto de enfoque");
    }
#endif
}
