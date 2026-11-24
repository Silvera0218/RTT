using System.Collections.Generic;

namespace Rotation
{
    // Derived from the 25 source WAVs: absolute RMS per 20ms, quantized to one byte.
    // Regenerate these envelopes when the source audio changes; hashes record the source version.
    internal static class RotationSoundEnvelopeData
    {
        internal const int SampleRate = 50;
        private static readonly Dictionary<string, byte[]> Envelopes = new Dictionary<string, byte[]>
        {
            // absorb.wav SHA256 a77d299338790e5cca5c057aee15adcb0757d2b4508ed6612b3f3eb652db831b
            { "absorb", new byte[] { 18, 37, 27, 44, 41, 41, 51, 47, 45, 53, 47, 48, 43, 40, 51, 47, 48, 51, 43, 99, 58, 51, 32, 14, 9, 4, 3, 1, 0 } },
            // blast.wav SHA256 47b3dabe7a5f5d58b4920f4e9f4668d513e994ef006f24d9150125384ec71bd2
            { "blast", new byte[] { 86, 123, 102, 89, 72, 68, 71, 47, 48, 42, 37, 32, 29, 22, 20, 15, 14, 10, 10, 5, 5, 5, 0, 0, 0, 0, 0, 0 } },
            // clear1.wav SHA256 6e3285a8be7669b3569a656c0b06e2dd708d30588e683722dc596ea1f7ad76d0
            { "clear1", new byte[] { 75, 67, 78, 79, 76, 86, 93, 68, 50, 38, 29, 19, 14, 11, 8, 6, 5, 5, 4, 3, 3, 2, 2, 1, 0, 0, 0, 0 } },
            // clear2.wav SHA256 179ad755e8e670b310ce471a95acd74be654fe46bcebf809995591dfffc529e7
            { "clear2", new byte[] { 69, 68, 81, 76, 81, 81, 72, 68, 46, 34, 21, 15, 11, 8, 6, 6, 5, 5, 5, 4, 3, 2, 2, 1, 1, 0, 0, 0, 0, 0 } },
            // clear3.wav SHA256 1d57e97110668b3f6728fa15509b8df6a547cb80e0c16c1eb02577986d768c80
            { "clear3", new byte[] { 70, 71, 53, 87, 70, 67, 76, 74, 58, 55, 84, 63, 53, 41, 35, 29, 23, 19, 19, 16, 13, 10, 7, 6, 5, 5, 5, 4, 3, 3, 2, 2, 0, 0, 0 } },
            // clear4.wav SHA256 1e74197041b497e2c2c7ae1d40453aa3ff689c39bd76023451a94848d48b1c17
            { "clear4", new byte[] { 71, 85, 81, 76, 74, 58, 63, 60, 61, 70, 54, 61, 53, 47, 39, 32, 32, 24, 34, 26, 26, 19, 14, 12, 9, 7, 5, 4, 4, 3, 2, 1, 1, 0, 0, 0, 0, 0, 0 } },
            // click.wav SHA256 9a094f2420f2fe2085866e7876a68503470e51fa74dc3c58a8f876defdabe462
            { "click", new byte[] { 48, 18, 2 } },
            // collect.wav SHA256 d750236bf99f23ba0e19834090d783689ac3336e9033716530709a876cc3b2b3
            { "collect", new byte[] { 68, 40, 16, 80, 81, 67, 54, 41, 30, 20, 12, 6, 0, 0, 0 } },
            // color.wav SHA256 b71f5d351dfee6ad630c759b636773f714a3fd9622d1b9c2725b1b0e02b6ce4e
            { "color", new byte[] { 69, 55, 65, 67, 53, 74, 54, 70, 63, 59, 71, 49, 75, 59, 38, 22, 9, 3, 0, 0, 0 } },
            // down.wav SHA256 3695629ad57d40016c6d4d7e45ff9d267e5631c8c218d7a2d397c628449cfa8c
            { "down", new byte[] { 78, 55, 32, 12, 1 } },
            // drop.wav SHA256 f12d6e16da341a34a0991507c198c9bf9b8fbbed2c192c7ce857c9d7a10797b1
            { "drop", new byte[] { 91, 83, 113, 100, 95, 110, 89, 112, 105, 81, 77, 43, 17, 5 } },
            // fail.wav SHA256 9ff89537742f4cacfda79695dce7ad1832da0757c70050c50bdcdc8c7910cbdd
            { "fail", new byte[] { 112, 99, 88, 68, 54, 43, 30, 20, 12, 6, 0, 113, 101, 84, 69, 55, 41, 30, 21, 12, 7, 0, 111, 103, 84, 71, 55, 42, 30, 20, 12, 7, 0, 113, 116, 103, 91, 89, 78, 67, 63, 55, 47, 43, 33, 30, 25, 16, 16, 8, 9, 5, 0, 0, 0, 0 } },
            // full.wav SHA256 0198e4b591f749e73bcf1654de859156ad32dcd4acd3cd3a17a89d7ac273d52c
            { "full", new byte[] { 35, 32, 33, 32, 35, 39, 35, 34, 34, 36, 37, 24, 47, 36, 26, 21, 30, 75, 60, 48, 36, 26, 19, 14, 12, 9, 7, 6, 4, 3, 3, 2, 2, 2, 1, 1, 0, 0 } },
            // gather.wav SHA256 7676c14777fb7f61a6c7c9f8aa064d8e80b6e8f80690e5b3f5892c21a665a32b
            { "gather", new byte[] { 43, 58, 55, 61, 63, 64, 57, 60, 62, 55, 54, 44, 39, 28, 20, 13, 7, 3, 1 } },
            // heavy.wav SHA256 a4c7a00d5dac7f5478aae197055656ff92896e2d3b151a23c5b5d654a5137014
            { "heavy", new byte[] { 100, 90, 55, 92, 79, 62, 48, 39, 30, 23, 17, 11, 6, 4, 0, 0, 0, 0 } },
            // item.wav SHA256 2a1c80ac75bbaac8eab992ac4f20db88dc3d7e35d1667e340a0816815029f046
            { "item", new byte[] { 85, 80, 70, 60, 51, 41, 34, 27, 21, 14, 10, 6, 3, 0, 0 } },
            // land.wav SHA256 63e9ed55a88ecd4e72db9edb03b898516994a3f149d8b48ca089052d0dabd522
            { "land", new byte[] { 54, 74, 70, 51, 47, 44, 36, 30, 24, 21, 18, 14, 12, 9, 6, 3, 1 } },
            // miss.wav SHA256 59147c0cda72e0d8c9cb2db933327e230ebe4f87c0a08383c3a77e0248f9f1cc
            { "miss", new byte[] { 121, 98, 70, 49, 74, 91, 65, 38, 16, 100, 85, 63, 48, 32, 19, 11, 6, 0 } },
            // move.wav SHA256 47351e1e663953488db6b8d0ab3eb2a50ea8983c2edef540d9d30ef61bdf88bd
            { "move", new byte[] { 48, 12, 0 } },
            // phase.wav SHA256 b903ebff6334725e924af5caf32da5ca0b07572b903ea7024ce152ab78f7a32d
            { "phase", new byte[] { 68, 50, 79, 58, 76, 60, 74, 63, 71, 64, 68, 68, 64, 71, 61, 76, 47, 27, 12, 4, 0, 0, 0 } },
            // revive.wav SHA256 60ab02cf731ff99c3d6776e16d956f434796c0e255e62b5bf34708c0a7240d4f
            { "revive", new byte[] { 83, 61, 38, 20, 44, 79, 55, 33, 16, 61, 73, 49, 28, 13, 74, 66, 43, 24, 10, 83, 60, 38, 20, 44, 87, 73, 59, 46, 35, 24, 16, 9, 5, 0, 0 } },
            // rotate.wav SHA256 4f90e69d544aa74b605427ec8e8c7361ae4fab1013735ab80fe03362e33c43fd
            { "rotate", new byte[] { 63, 37, 13, 2 } },
            // score.wav SHA256 a3ef15c85b73e0a85765bf2e59071dee40608e710cbc6d9cbf14a85898eed656
            { "score", new byte[] { 42, 46, 56, 41, 64, 34, 52, 40, 53, 40, 54, 46, 59, 53, 46, 53, 54, 57, 42, 53, 82, 56, 47, 35, 27, 20, 15, 11, 9, 7, 5, 4, 1 } },
            // turn.wav SHA256 93a15aa6994e94c0eb4354480d95aa4a4d148ee9ff6b2e08a2433ab650714c1c
            { "turn", new byte[] { 17, 13, 4, 2, 13, 4, 33, 15, 38, 33, 5, 2, 1, 1, 0 } },
            // win.wav SHA256 09a18fd118f41b12e48fbcf4f0eaa81dbb0f12e330feff98f978947a319905a8
            { "win", new byte[] { 104, 80, 47, 36, 27, 65, 81, 51, 33, 18, 9, 83, 63, 39, 21, 8, 80, 106, 84, 65, 52, 42, 31, 21, 14, 7, 2, 65, 85, 59, 37, 20, 7, 83, 111, 97, 88, 76, 75, 65, 57, 54, 44, 41, 36, 28, 26, 21, 16, 15, 8, 8, 6, 0, 0, 0, 0, 0 } },
        };
        internal static bool TryGet(string clipName, out byte[] envelope) => Envelopes.TryGetValue(clipName, out envelope);
    }
}
