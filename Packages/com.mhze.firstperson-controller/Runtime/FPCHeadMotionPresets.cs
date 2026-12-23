using UnityEngine;

namespace MHZE.FirstPersonController
{
    /// <summary>
    /// The versions a new <see cref="FPCHeadMotionProfile"/> starts with. The strides are real ones: the head of single people walking
    /// and running, from the CMU Graphics Lab Motion Capture Database (mocap.cs.cmu.edu, free to use; walks 16_58, 38_02 and 104_05,
    /// runs 09_05 and 35_22), measured at 120 pictures a second and put into a few keys. The heavier versions fall later and faster
    /// into the landing than those people did. The landings and the leaning are made by hand, after takes of people starting,
    /// stopping and turning in the same collection.
    /// </summary>
    public static class FPCHeadMotionPresets
    {
        public static FPCHeadMotionVersion[] All() => new[] { Natural(), Heavy(), BodyCamera() };

        /// <summary>A quick hard stop, thrown back a little, and still again after 0.18 s.</summary>
        public static AnimationCurve DefaultLanding() => Curve(0f, 0f, 27f, 0.047f, 1f, 0f, 0.1f, -0.3f, 0f, 0.14f, 0.1f, 0f, 0.175f, 0f, 0f);

        /// <summary>As those people walked and ran, a little calmer.</summary>
        public static FPCHeadMotionVersion Natural() => new FPCHeadMotionVersion
        {
            name = "A Natural",
            neckSeconds = 0.03f, smallLanding = 0.35f, variation = 0.15f, strayMetres = 0.003f, strayDegrees = 0.3f,
            landing = Curve(0f, 0f, 24f, 0.052f, 1f, 0f, 0.115f, -0.12f, 0f, 0.17f, 0f, 0f),
            walk = new FPCHeadGait
            {
                up = Curve(0f, -0.01573f, -0.13369f, 0.26f, 0.019f, -0.08906f, 0.49f, -0.01175f, -0.16946f, 0.76f, 0.00899f, -0.16342f, 1f, -0.01573f, -0.13369f),
                side = Curve(0f, -0.00292f, -0.07534f, 0.25f, -0.01622f, 0.05742f, 0.45f, -0.00079f, 0.06043f, 0.74f, 0.01589f, -0.05309f, 1f, -0.00292f, -0.07534f),
                forward = Curve(0f, 0.00005f, 0.05172f, 0.27f, 0.00144f, -0.12178f, 0.51f, -0.00705f, 0.05495f, 0.65f, 0.00581f, 0.03912f, 0.81f, -0.00006f, -0.06728f, 1f, 0.00005f, 0.05172f),
                nod = Curve(0f, 0.588f, 5.711f, 0.25f, -0.056f, 4.077f, 0.48f, -0.813f, 1.524f, 0.74f, 0.35f, 10.344f, 0.95f, 0.374f, 3.832f, 1f, 0.588f, 5.711f),
                turn = Curve(0f, -1.078f, -0.408f, 0.22f, -0.729f, 1.666f, 0.49f, 0.79f, 0.926f, 0.77f, 0.669f, -13.792f, 1f, -1.078f, -0.408f),
                lean = Curve(0f, 0.664f, -1.529f, 0.27f, 0.296f, -12.319f, 0.43f, -1.016f, 0.136f, 0.68f, -0.418f, 4.54f, 1f, 0.664f, -1.529f),
                landingDrop = 0.01f, landingNod = 0.7f, landingLean = 0.2f, landingForward = 0.003f,
            },
            run = new FPCHeadGait
            {
                up = Curve(0f, 0.01156f, -0.44922f, 0.24f, -0.02128f, 0.41248f, 0.48f, 0.0129f, -0.33372f, 0.64f, -0.02392f, 0.10928f, 0.8f, 0.01812f, 0.26524f, 1f, 0.01156f, -0.44922f),
                side = Curve(0f, -0.00776f, -0.10209f, 0.24f, -0.01416f, 0.10539f, 0.57f, 0.01385f, 0.0983f, 0.78f, 0.01058f, -0.1043f, 1f, -0.00776f, -0.10209f),
                forward = Curve(0f, 0.01229f, 0.06624f, 0.24f, -0.01091f, -0.02992f, 0.39f, -0.00428f, -0.01002f, 0.48f, -0.00288f, 0.09347f, 0.78f, 0.00024f, 0.13709f, 1f, 0.01229f, 0.06624f),
                nod = Curve(0f, -1.023f, -0.538f, 0.26f, 0.954f, 3.303f, 0.49f, -0.073f, -3.139f, 0.76f, 0.183f, -2.619f, 1f, -1.023f, -0.538f),
                turn = Curve(0f, -1.679f, 7.599f, 0.26f, 0.488f, 14.057f, 0.45f, 1.959f, -2.127f, 0.78f, -0.953f, -16.632f, 1f, -1.679f, 7.599f),
                lean = Curve(0f, 0.195f, 4.488f, 0.3f, 0.406f, -4.194f, 0.52f, 0.574f, 0.571f, 0.72f, -1.141f, -8.553f, 1f, 0.195f, 4.488f),
                landingDrop = 0.015f, landingNod = 1.1f, landingLean = 0.35f, landingForward = 0.005f,
            },
            start = new FPCHeadShove { move = Curve(0f, 0f, 0f, 0.24f, 1f, 0f, 1f, 0f, 0f), metres = 0.006f, drop = 0.002f, degrees = 0.22f, most = 6f },
            stop = new FPCHeadShove { move = Curve(0f, 0f, 0f, 0.12f, 1f, 0f, 0.32f, -0.22f, 0f, 0.6f, 0f, 0f), metres = 0.006f, drop = 0.0035f, degrees = 0.28f, most = 6f },
            turn = new FPCHeadShove { move = Curve(0f, 0f, 0f, 0.2f, 1f, 0f, 0.8f, 0f, 0f), metres = 0.005f, drop = 0.001f, degrees = 0.28f, most = 6f },
        };

        /// <summary>The whole weight comes down on every foot.</summary>
        public static FPCHeadMotionVersion Heavy() => new FPCHeadMotionVersion
        {
            name = "B Heavy",
            neckSeconds = 0.035f, smallLanding = 0.4f, variation = 0.22f, strayMetres = 0.005f, strayDegrees = 0.5f,
            landing = Curve(0f, 0f, 27f, 0.047f, 1f, 0f, 0.1f, -0.3f, 0f, 0.14f, 0.1f, 0f, 0.175f, 0f, 0f),
            walk = new FPCHeadGait
            {
                up = Curve(0f, -0.00873f, -0.21195f, 0.06f, -0.01981f, 0.01176f, 0.22f, 0.00187f, 0.25702f, 0.39f, 0.00658f, -0.22981f, 0.5f, -0.00742f, 0.10956f, 0.55f, -0.01388f, -0.07545f, 0.7f, 0.00336f, 0.27989f, 0.9f, 0.01037f, -0.30543f, 1f, -0.00873f, -0.21195f),
                side = Curve(0f, 0.00457f, -0.13206f, 0.24f, -0.02461f, 0.02348f, 0.55f, 0.00775f, 0.17895f, 0.76f, 0.01969f, -0.06714f, 1f, 0.00457f, -0.13206f),
                forward = Curve(0f, -0.00168f, 0.04399f, 0.2f, -0.00312f, -0.04912f, 0.52f, 0.00476f, 0.1288f, 0.67f, 0.01335f, -0.09172f, 0.84f, -0.00634f, -0.05369f, 1f, -0.00168f, 0.04399f),
                nod = Curve(0f, -0.6f, -4.95f, 0.23f, -0.837f, 5.646f, 0.57f, 0.618f, 1.933f, 0.74f, 0.948f, 0.805f, 1f, -0.6f, -4.95f),
                turn = Curve(0f, -0.788f, 4.96f, 0.26f, 0.642f, 21.767f, 0.54f, 1.021f, -2.061f, 0.76f, -1.12f, -3.988f, 1f, -0.788f, 4.96f),
                lean = Curve(0f, 0.691f, 6.469f, 0.25f, 1.386f, 3.656f, 0.51f, -0.867f, -3.193f, 0.68f, -1.386f, -2.444f, 1f, 0.691f, 6.469f),
                landingDrop = 0.014f, landingNod = 1.1f, landingLean = 0.35f, landingForward = 0.005f,
            },
            run = new FPCHeadGait
            {
                up = Curve(0f, -0.00472f, -0.61476f, 0.08f, -0.03858f, -0.0514f, 0.22f, -0.00718f, 0.39838f, 0.43f, 0.01824f, -0.12149f, 0.55f, -0.02182f, -0.3f, 0.72f, 0.00367f, 0.31378f, 1f, -0.00472f, -0.61476f),
                side = Curve(0f, -0.01121f, -0.14746f, 0.24f, -0.02045f, 0.15223f, 0.57f, 0.02001f, 0.14199f, 0.78f, 0.01528f, -0.15065f, 1f, -0.01121f, -0.14746f),
                forward = Curve(0f, 0.01639f, 0.08831f, 0.24f, -0.01455f, -0.03989f, 0.39f, -0.00571f, -0.01337f, 0.48f, -0.00384f, 0.12462f, 0.78f, 0.00032f, 0.18278f, 1f, 0.01639f, 0.08831f),
                nod = Curve(0f, -1.535f, -0.806f, 0.26f, 1.432f, 4.955f, 0.49f, -0.11f, -4.709f, 0.76f, 0.274f, -3.928f, 1f, -1.535f, -0.806f),
                turn = Curve(0f, -2.519f, 11.398f, 0.26f, 0.732f, 21.085f, 0.45f, 2.938f, -3.191f, 0.78f, -1.43f, -24.947f, 1f, -2.519f, 11.398f),
                lean = Curve(0f, 0.292f, 6.733f, 0.3f, 0.609f, -6.291f, 0.52f, 0.861f, 0.857f, 0.72f, -1.711f, -12.83f, 1f, 0.292f, 6.733f),
                landingDrop = 0.026f, landingNod = 2.2f, landingLean = 0.8f, landingForward = 0.012f,
            },
            start = new FPCHeadShove { move = Curve(0f, 0f, 0f, 0.22f, 1f, 0f, 1f, 0f, 0f), metres = 0.008f, drop = 0.004f, degrees = 0.36f, most = 6f },
            stop = new FPCHeadShove { move = Curve(0f, 0f, 0f, 0.11f, 1f, 0f, 0.29f, -0.36f, 0f, 0.48f, 0.1f, 0f, 0.7f, 0f, 0f), metres = 0.01f, drop = 0.0065f, degrees = 0.46f, most = 6f },
            turn = new FPCHeadShove { move = Curve(0f, 0f, 0f, 0.18f, 1f, 0f, 0.8f, 0f, 0f), metres = 0.008f, drop = 0.0015f, degrees = 0.46f, most = 6f },
        };

        /// <summary>Rough and uneven, as from a camera strapped to him.</summary>
        public static FPCHeadMotionVersion BodyCamera() => new FPCHeadMotionVersion
        {
            name = "C Heavy and rough, like a body camera",
            neckSeconds = 0.02f, smallLanding = 0.45f, variation = 0.33f, strayMetres = 0.007f, strayDegrees = 0.8f,
            landing = Curve(0f, 0f, 30f, 0.043f, 1f, 0f, 0.092f, -0.45f, 0f, 0.135f, 0.24f, 0f, 0.172f, -0.09f, 0f, 0.21f, 0f, 0f),
            walk = new FPCHeadGait
            {
                up = Curve(0f, -0.01087f, -0.47404f, 0.06f, -0.03182f, 0.01262f, 0.27f, 0.01565f, 0.11546f, 0.5f, -0.01793f, -0.3717f, 0.8f, 0.02649f, 0.00574f, 1f, -0.01087f, -0.47404f),
                side = Curve(0f, 0.00636f, -0.11138f, 0.29f, -0.03f, 0.07913f, 0.53f, 0.00151f, 0.18747f, 0.69f, 0.02549f, 0.05349f, 1f, 0.00636f, -0.11138f),
                forward = Curve(0f, 0.02082f, -0.0133f, 0.16f, 0.00277f, -0.05407f, 0.56f, -0.01316f, 0.08161f, 0.84f, 0.00875f, 0.09015f, 1f, 0.02082f, -0.0133f),
                nod = Curve(0f, -0.611f, -2.452f, 0.25f, 0.844f, 35.154f, 0.47f, 0.486f, -7.576f, 0.68f, -1.318f, 5.393f, 0.84f, 0.755f, 6.349f, 1f, -0.611f, -2.452f),
                turn = Curve(0f, 0.058f, 7.461f, 0.27f, 2.278f, 3.929f, 0.59f, -1.392f, -13.104f, 0.74f, -2.121f, -6.777f, 1f, 0.058f, 7.461f),
                lean = Curve(0f, 1.441f, 10.119f, 0.17f, 2.249f, 1.265f, 0.51f, -1.905f, -5.372f, 0.77f, -1.164f, 12.669f, 1f, 1.441f, 10.119f),
                landingDrop = 0.021f, landingNod = 1.7f, landingLean = 0.6f, landingForward = 0.008f,
            },
            run = new FPCHeadGait
            {
                up = Curve(0f, -0.01056f, -0.70932f, 0.1f, -0.04698f, 0.18556f, 0.31f, 0.02809f, 0.08476f, 0.42f, 0.02702f, -0.13333f, 0.52f, -0.01764f, -0.62957f, 0.71f, -0.00245f, 0.45478f, 1f, -0.01056f, -0.70932f),
                side = Curve(0f, -0.00212f, -0.12538f, 0.22f, -0.02673f, 0.21066f, 0.5f, 0.01636f, 0.21597f, 0.82f, 0.00436f, -0.05395f, 1f, -0.00212f, -0.12538f),
                forward = Curve(0f, 0.01225f, -0.09858f, 0.26f, -0.02445f, 0.19307f, 0.49f, 0.00339f, 0.17208f, 0.75f, 0.00842f, 0.10739f, 1f, 0.01225f, -0.09858f),
                nod = Curve(0f, 1.406f, -16.753f, 0.19f, -1.143f, -6.437f, 0.49f, -1.624f, 3.901f, 0.73f, 1.447f, 11.253f, 1f, 1.406f, -16.753f),
                turn = Curve(0f, -3.608f, 4.772f, 0.34f, 3.097f, 12.814f, 0.55f, 3.404f, -9.045f, 0.7f, -0.293f, -34.525f, 1f, -3.608f, 4.772f),
                lean = Curve(0f, 0.519f, -28.814f, 0.34f, -0.567f, 7.607f, 0.49f, -0.961f, -5.236f, 0.64f, 1.524f, 18.175f, 0.76f, 1.049f, -14.359f, 1f, 0.519f, -28.814f),
                landingDrop = 0.034f, landingNod = 3.1f, landingLean = 1.2f, landingForward = 0.018f,
            },
            start = new FPCHeadShove { move = Curve(0f, 0f, 0f, 0.2f, 1f, 0f, 1f, 0f, 0f), metres = 0.01f, drop = 0.006f, degrees = 0.5f, most = 6f },
            stop = new FPCHeadShove { move = Curve(0f, 0f, 0f, 0.1f, 1f, 0f, 0.27f, -0.45f, 0f, 0.46f, 0.18f, 0f, 0.75f, 0f, 0f), metres = 0.013f, drop = 0.009f, degrees = 0.65f, most = 6f },
            turn = new FPCHeadShove { move = Curve(0f, 0f, 0f, 0.17f, 1f, 0f, 0.8f, 0f, 0f), metres = 0.011f, drop = 0.002f, degrees = 0.7f, most = 6f },
        };

        // Keys as time, value, slope.
        private static AnimationCurve Curve(params float[] k)
        {
            var keys = new Keyframe[k.Length / 3];
            for (int i = 0; i < keys.Length; i++) keys[i] = new Keyframe(k[i * 3], k[i * 3 + 1], k[i * 3 + 2], k[i * 3 + 2]);
            return new AnimationCurve(keys);
        }
    }
}
