using UnityEngine;
using UnityEngine.SceneManagement;

public class Boton : MonoBehaviour
{
    [SerializeField] private string nombreEscena;

    public void IrAEscena()
    {
        SceneManager.LoadScene(nombreEscena);
    }
}