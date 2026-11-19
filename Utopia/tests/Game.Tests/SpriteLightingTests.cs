using GameCore;
using Xunit;

namespace Game.Tests
{
    /// <summary>亮度与法线生成(技术设计 12 §4.2)。</summary>
    public class SpriteLightingTests
    {
        static byte[] Rgba(params (byte r, byte g, byte b, byte a)[] px)
        {
            var o = new byte[px.Length * 4];
            for (int i = 0; i < px.Length; i++)
            {
                o[i * 4] = px[i].r; o[i * 4 + 1] = px[i].g;
                o[i * 4 + 2] = px[i].b; o[i * 4 + 3] = px[i].a;
            }
            return o;
        }

        [Fact]
        public void Luminance_White_IsOne()
        {
            var l = SpriteLighting.Luminance(Rgba((255, 255, 255, 255)), 1, 1);
            Assert.Equal(1f, l[0], 2);
        }

        [Fact]
        public void Normals_FlatSurface_PointsStraightUp()
        {
            var luma = new float[9];
            for (int i = 0; i < 9; i++) luma[i] = 0.5f;
            var alpha = new byte[9];
            for (int i = 0; i < 9; i++) alpha[i] = 255;

            var n = SpriteLighting.Normals(luma, alpha, 3, 3, 1f);
            int c = (1 * 3 + 1) * 3;
            Assert.Equal(0f, n[c], 2);
            Assert.Equal(0f, n[c + 1], 2);
            Assert.Equal(1f, n[c + 2], 2);
        }

        [Fact]
        public void Normals_BrighterToTheRight_PointsRight()
        {
            // 1x3:左暗右亮 → 法线 x 为正(朝光源)
            var luma = new[] { 0.2f, 0.5f, 0.9f };
            var alpha = new byte[] { 255, 255, 255 };

            var n = SpriteLighting.Normals(luma, alpha, 3, 1, 1f);
            Assert.True(n[1 * 3] > 0.2f);
            Assert.True(n[1 * 3 + 2] > 0f);
        }

        [Fact]
        public void Normals_TransparentPixel_FallsBackToFlat()
        {
            var luma = new[] { 0f, 0f, 0f, 0f, 0f, 1f, 0f, 0f, 0f };
            var alpha = new byte[9];          // 全透明
            var n = SpriteLighting.Normals(luma, alpha, 3, 3, 1f);
            for (int i = 0; i < 9; i++)
            {
                Assert.Equal(0f, n[i * 3], 2);
                Assert.Equal(0f, n[i * 3 + 1], 2);
                Assert.Equal(1f, n[i * 3 + 2], 2);
            }
        }

        [Fact]
        public void Normals_ThinStrip_DoesNotReadOutsideImage()
        {
            // 1x3:若越界读取,边缘会算出巨大梯度;正确实现应给平坦法线
            var luma = new[] { 0.5f, 0.5f, 0.5f };
            var alpha = new byte[] { 255, 255, 255 };
            var n = SpriteLighting.Normals(luma, alpha, 3, 1, 1f);
            for (int i = 0; i < 3; i++)
            {
                Assert.Equal(0f, n[i * 3], 2);
                Assert.Equal(1f, n[i * 3 + 2], 2);
            }
        }

        [Fact]
        public void EstimatePaintedLight_Uniform_ConfidenceNearZero()
        {
            var luma = new float[16];
            for (int i = 0; i < 16; i++) luma[i] = 0.4f;
            var p = SpriteLighting.EstimatePaintedLight(luma, 4, 4);
            Assert.True(p.Confidence < 0.05f);
        }

        [Fact]
        public void EstimatePaintedLight_TopLeftBright_PointsUpLeft()
        {
            // 4x4,左上最亮
            var luma = new float[16];
            for (int y = 0; y < 4; y++)
                for (int x = 0; x < 4; x++)
                    luma[y * 4 + x] = 1f - (x + y) * 0.15f;
            var p = SpriteLighting.EstimatePaintedLight(luma, 4, 4);
            Assert.True(p.DirX < 0f);
            Assert.True(p.DirY < 0f);
            Assert.True(p.Confidence > 0.5f);
        }

        [Fact]
        public void CacheKey_DifferentPacks_Differ()
        {
            Assert.NotEqual(
                SpriteLighting.CacheKey("res", "terrain/terrain_atlas.png", 1),
                SpriteLighting.CacheKey("user:abc", "terrain/terrain_atlas.png", 1));
        }

        [Fact]
        public void EncodeNormals_MapsMinusOneToOne_To_ZeroTo255()
        {
            var bytes = SpriteLighting.EncodeNormals(new[] { 1f, 0f, 0f, 0f, 1f, 0f, 0f, 0f, 1f });
            Assert.Equal(255, bytes[0]);   // +1 → 255
            Assert.Equal(128, bytes[3]);   // 0 → 128
        }

        [Fact]
        public void EncodePainted_LowConfidence_StaysReadable()
        {
            var p = new PaintedLight(0f, -1f, 0.8f, 0.1f);
            var b = SpriteLighting.EncodePainted(new[] { p });
            Assert.Equal(128, b[0]);       // dirX=0 → 中点
            Assert.Equal(0, b[1]);         // dirY=-1 → 0
            Assert.Equal(204, b[2]);       // 0.8 * 255
            Assert.Equal(26, b[3]);        // 0.1 * 255
        }

        [Fact]
        public void NormalsTiles_AdjacentTiles_DoNotBleedAcrossBorder()
        {
            // 左 tile 0.2、右 tile 0.8:分块算法在瓦片边界必须平坦,
            // 整图算法会跨瓦片取梯度(旧实现的真实缺陷)。
            int w = 8, h = 4;
            var luma = new float[w * h];
            var alpha = new byte[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    luma[y * w + x] = x < 4 ? 0.2f : 0.8f;
                    alpha[y * w + x] = 255;
                }

            var tiled = SpriteLighting.NormalsTiles(luma, alpha, w, h, 4, 4, 1f);
            Assert.Equal(0f, tiled[3 * 3], 2);
            Assert.Equal(0f, tiled[4 * 3], 2);

            var whole = SpriteLighting.Normals(luma, alpha, w, h, 1f);
            Assert.NotEqual(0f, whole[3 * 3]);
        }

        [Fact]
        public void EstimatePaintedLightTiles_SeparatesMixedAtlas()
        {
            // 2 个 4x4 tile:左为渐变(有假光),右为纯色(无假光)。
            // 全图统一估计会互相抵消到置信度≈0,按 tile 必须能分开。
            int w = 8, h = 4;
            var luma = new float[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    luma[y * w + x] = x < 4 ? 1f - 0.15f * (x + y) : 0.4f;

            var tiles = SpriteLighting.EstimatePaintedLightTiles(luma, w, h, 4, 4);
            Assert.Equal(2, tiles.Length);
            Assert.True(tiles[0].Confidence > 0.5f);
            Assert.True(tiles[1].Confidence < 0.05f);
        }
    }
}
