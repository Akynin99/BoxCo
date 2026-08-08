using UnityEngine;
using UnityEngine.SceneManagement;

namespace BoxCo.Core
{
    /// <summary>
    /// Entry scene behaviour: hands over to the depot once services exist. Boot stays almost empty on
    /// purpose - it is the scene the network manager will live in, not a place for gameplay.
    /// </summary>
    public sealed class BootLoader : MonoBehaviour
    {
        private void Start()
        {
            SceneManager.LoadScene(SceneNames.Depot, LoadSceneMode.Single);
        }
    }
}
