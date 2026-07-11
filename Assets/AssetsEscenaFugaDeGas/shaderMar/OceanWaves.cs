using UnityEngine;

[RequireComponent(typeof(MeshFilter))]
public class OceanWaves : MonoBehaviour
{
    [Header("Olas Principales")]
    public float waveHeight = 0.5f;
    public float waveFrequency = 0.5f;
    public float waveSpeed = 1.0f;

    [Header("Olas Secundarias")]
    public float wave2Height = 0.2f;
    public float wave2Frequency = 1.2f;
    public float wave2Speed = 0.7f;
    public float wave2Direction = 45f;

    [Header("Olas Pequeñas (ruido)")]
    public float rippleHeight = 0.05f;
    public float rippleFrequency = 3.0f;
    public float rippleSpeed = 2.0f;

    private Mesh mesh;
    private Vector3[] baseVertices;
    private Vector3[] vertices;

    void Start()
    {
        mesh = GetComponent<MeshFilter>().mesh;
        // Guardar posiciones originales
        baseVertices = mesh.vertices;
        vertices = new Vector3[baseVertices.Length];
    }

    void Update()
    {
        float time = Time.time;
        float dir2 = wave2Direction * Mathf.Deg2Rad;

        for (int i = 0; i < baseVertices.Length; i++)
        {
            Vector3 v = baseVertices[i];

            // Ola principal (dirección X)
            float wave1 = Mathf.Sin(v.x * waveFrequency + time * waveSpeed) 
                        * waveHeight;

            // Ola secundaria (dirección diagonal)
            float wave2 = Mathf.Sin(
                (v.x * Mathf.Cos(dir2) + v.z * Mathf.Sin(dir2)) 
                * wave2Frequency + time * wave2Speed) 
                * wave2Height;

            // Pequeñas perturbaciones
            float ripple = Mathf.Sin(v.x * rippleFrequency * 1.3f + time * rippleSpeed)
                         * Mathf.Cos(v.z * rippleFrequency + time * rippleSpeed * 0.8f)
                         * rippleHeight;

            vertices[i] = new Vector3(v.x, v.y + wave1 + wave2 + ripple, v.z);
        }

        mesh.vertices = vertices;
        mesh.RecalculateNormals();
    }
}
