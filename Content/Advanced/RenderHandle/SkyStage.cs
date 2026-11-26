using InnoVault.RenderHandles;
using InnoVaultExample.Common;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.GameContent;
using Terraria.ID;
using Terraria.ModLoader;

//天空阶段演示：用天幕标尺切换三档（关 / 最远一片 / 最后一片）。开启后 DrawSky 在背景里画一条横带、
//一组等距竖线和一个套住玩家的方框：横带看切片的前后关系，竖线看批次还原得对不对，方框看真实相机。
//
//The sky stage demo: the Sky Ruler cycles three modes (off / farthest slice /
//final slice). While on, DrawSky paints a horizontal band, a row of evenly
//spaced vertical lines and a box around the player into the background: the
//band shows where the slice sits in depth, the lines show whether the batch was
//restored correctly, the box shows the real camera.
//https://innovault.wiki/cn/content/render-handle/

namespace InnoVaultExample.Content.Advanced.RenderHandles
{
    internal class SkyRulerHandle : RenderHandle
    {
        //0 关，1 画在最远一片，2 画在最后一片
        //
        //0 off, 1 draw in the farthest slice, 2 draw in the final slice
        private static int mode;

        public override bool CanLoad() => !Main.dedServ;

        //Active 为假时框架连切片都不构造，关闭状态下这个阶段没有任何开销
        //
        //While Active is false the framework does not even build the slice, so
        //the stage costs nothing when the demo is off
        public override bool Active => mode != 0;

        internal static int Cycle() => mode = (mode + 1) % 3;

        //天空阶段的契约：原版按深度由远到近分片画背景，每一片在所有 CustomSky 之后调用一次 DrawSky，
        //一帧会进来十几次，所以第一件事是挑出自己要的那一片。进来时批次是原版背景的批次：
        //要换状态就 slice.BeginBatch，返回前必须 slice.RestoreBatch。
        //
        //The sky stage contract: vanilla draws the background in depth slices from
        //far to near and calls DrawSky once per slice, after every CustomSky. That
        //is a dozen calls per frame, so the first job is picking the slice you
        //want. On entry the batch is the vanilla background batch: switch state
        //with slice.BeginBatch and always slice.RestoreBatch before returning.
        public override void DrawSky(SpriteBatch spriteBatch, in SkySlice slice) {
            //相机模式截图那条路的屏幕参数与正常帧不同，演示直接跳过
            //
            //The camera-mode capture path uses different screen values; skip it
            if (slice.Capturing) {
                return;
            }

            //Farthest：最远一片，原版的远山与云会画在它上面。Final：最后一片，盖住所有原版背景层
            //
            //Farthest: vanilla mountains and clouds draw on top of it.
            //Final: it covers every vanilla background layer
            bool wanted = mode == 1 ? slice.Farthest : slice.Final;
            if (!wanted) {
                return;
            }

            Texture2D pixel = TextureAssets.MagicPixel.Value;
            Rectangle source = new Rectangle(0, 0, 1, 1);
            //不要用 Main.screenWidth / screenHeight：原版在背景这一段把它们除以了背景缩放，
            //超宽屏上不是真实尺寸。切片给出的是当前渲染目标的像素尺寸
            //
            //Do not use Main.screenWidth / screenHeight here: vanilla divides them
            //by the background zoom in this part of the frame, so on very wide
            //screens they are not the real size. The slice hands out the pixel
            //size of the current render target
            int width = (int)slice.RealScreenSize.X;
            int height = (int)slice.RealScreenSize.Y;

            //地表背景与地狱背景各有一整套切片，屏幕底边够得着地狱时两套都会来。这里地狱那一套换成橙色，
            //最远一片用青色、最后一片用紫色，一眼能分清当前画的是哪一片
            //
            //The surface and the underworld each get a full set of slices; both
            //arrive when the screen bottom reaches the underworld. The underworld
            //set is painted orange, the farthest slice cyan and the final slice
            //violet, so the current slice is obvious at a glance
            Color tint = slice.Underworld ? new Color(255, 140, 60) : mode == 1 ? new Color(80, 220, 255) : new Color(200, 110, 255);

            //默认矩阵是单位矩阵：坐标就是屏幕像素
            //
            //The default matrix is identity: coordinates are plain screen pixels
            slice.BeginBatch(spriteBatch, SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.PointClamp);

            //横带：屏幕三成高处一条半透明的带子
            //
            //The band: a translucent strip at 30% of the screen height
            int bandHeight = height / 8;
            spriteBatch.Draw(pixel, new Rectangle(0, (int)(height * 0.3f), width, bandHeight), source, tint * 0.45f);

            //竖线：每隔一百像素一根。批次没有还原对的话，排在它后面的原版背景层会整体错位，
            //缩放不为 1（窗口宽过 1920）时最明显
            //
            //The lines: one every hundred pixels. If the batch were restored
            //wrongly, the vanilla layers drawn after this would shift as a whole,
            //most visibly when the background zoom is not 1 (window wider than 1920)
            for (int x = 0; x < width; x += 100) {
                spriteBatch.Draw(pixel, new Rectangle(x, (int)(height * 0.3f), 2, bandHeight), source, tint);
            }

            //方框：套住玩家。世界坐标要减去切片给的真实相机，再过一遍游戏缩放矩阵，
            //这样任何缩放下方框都贴着玩家；直接用 Main.screenPosition 的话缩放时会漂
            //
            //The box: around the player. World positions minus the real camera
            //from the slice, then through the game zoom matrix, keep the box glued
            //to the player at any zoom; Main.screenPosition would drift under zoom
            Vector2 center = Vector2.Transform(Main.LocalPlayer.Center - slice.RealScreenPosition, Main.GameViewMatrix.TransformationMatrix);
            int half = (int)(48f * Main.GameViewMatrix.Zoom.X);
            int left = (int)center.X - half;
            int top = (int)center.Y - half;
            int side = half * 2;
            spriteBatch.Draw(pixel, new Rectangle(left, top, side, 2), source, tint);
            spriteBatch.Draw(pixel, new Rectangle(left, top + side - 2, side, 2), source, tint);
            spriteBatch.Draw(pixel, new Rectangle(left, top, 2, side), source, tint);
            spriteBatch.Draw(pixel, new Rectangle(left + side - 2, top, 2, side), source, tint);

            //把批次还给原版：照进入时的快照重开，矩阵、采样、排序都与原版背景那一段一致
            //
            //Hand the batch back to vanilla: it is reopened from the snapshot taken
            //on entry, so matrix, sampler and sort mode match the vanilla background
            slice.RestoreBatch(spriteBatch);
        }

        public override void Unload() => mode = 0;
    }

    internal class SkyRuler : ModItem
    {
        public override string Texture => "InnoVaultExample/Assets/Emblem/Seal";

        public override void SetDefaults() {
            Item.width = 30;
            Item.height = 30;
            Item.maxStack = 1;
            Item.useStyle = ItemUseStyleID.HoldUp;
            Item.useTime = Item.useAnimation = 20;
            Item.UseSound = SoundID.Item4;
            Item.rare = ItemRarityID.LightPurple;
            Item.value = Item.sellPrice(silver: 50);
        }

        //背景画成什么样是「你的屏幕」的事，只在触发方本地切档，不同步
        //
        //How the background looks belongs to "your screen": the mode only
        //changes on the triggering client and nothing is synced
        public override bool? UseItem(Player player) {
            if (!Main.dedServ && player.whoAmI == Main.myPlayer) {
                int mode = SkyRulerHandle.Cycle();
                //天空阶段的钩子没装上时这个阶段不会触发，给一句提示免得以为演示坏了
                //
                //If the sky stage hook failed to install the stage never fires;
                //say so instead of looking broken
                string key = RenderHandleLoader.SkyStageAvailable ? $"Mode{mode}" : "Unavailable";
                Main.NewText(this.GetLocalizedValue(key), new Color(200, 170, 255));
            }
            return true;
        }
    }

    internal class SkyStageEntry : IDemoEntry
    {
        public string Id => "SkyStage";
        public string Chapter => "Advanced";
        public string WikiSlug => "content/render-handle";
        public string SourcePath => "Content/Advanced/RenderHandle/SkyStage.cs";
        public int DemoItemType => ModContent.ItemType<SkyRuler>();
        public int SortIndex => 21;
    }
}
