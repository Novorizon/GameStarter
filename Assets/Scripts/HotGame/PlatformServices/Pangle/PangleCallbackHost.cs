#if ENABLE_PANGLE
using System;
using UnityEngine;
using UnityEngine.Scripting;

namespace Game.PlatformServices.Pangle
{
    internal sealed class PangleCallbackHost : MonoBehaviour
    {
        [Serializable]
        internal sealed class Response
        {
            [Preserve] public string requestId = "";
            [Preserve] public string kind = "";
            [Preserve] public string label = "";
            [Preserve] public double amount = 0;
        }

        internal Action<Response> Received;

        [Preserve]
        public void OnPangleResult(string json)
        {
            Response response;
            try
            {
                response = JsonUtility.FromJson<Response>(json);
            }
            catch (ArgumentException)
            {
                return;
            }
            if (response != null && !string.IsNullOrEmpty(response.requestId))
            {
                Received?.Invoke(response);
            }
        }
    }
}
#endif
