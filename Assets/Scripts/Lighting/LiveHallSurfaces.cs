using UnityEngine;

namespace ContextStage
{
    // Texture references disambiguate identically named frames in different clips.
    public sealed class LiveHallSurfaces : ScriptableObject
    {
        [System.Serializable]
        public struct Frame
        {
            public Texture2D source;
            public Vector4 scaleOffset;
        }

        public Shader lightingShader;
        public Texture2D band;
        public Texture2D equipment;
        public Frame[] frames;
    }
}
