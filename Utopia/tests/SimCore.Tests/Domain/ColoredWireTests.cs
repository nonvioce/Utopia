using System.IO;
using SimCore.Domain.AutoCore;
using SimCore.Infra;
using SimCore.World;
using Xunit;

namespace SimCore.Tests.Domain
{
    /// <summary>
    /// B4-c1 可染色线缆:同色才连通、异色不连通、颜色随存档往返。
    /// 颜色值来自 <c>data/rules/automation.json</c> 的 <c>wire_colors</c> 配置表
    /// (0 = 默认色,与旧存档/旧行为一致)。
    /// </summary>
    public sealed class ColoredWireTests
    {
        private static byte ColorOf(SimEngine engine, string key)
        {
            byte id = engine.Content.Automation.WireColorIdOf(key);
            Assert.NotEqual((byte)0, id);
            return id;
        }

        [Fact]
        public void 染色线缆_同色连通()
        {
            SimEngine engine = TestSim.NewEngine();
            Cell c = TestSim.PlayerCell(engine);
            uint sw = TestSim.PlaceMachine(engine, new Cell(c.X, c.Y + 2), "machine:logic_switch");
            uint wire = TestSim.PlaceMachine(engine, new Cell(c.X + 1, c.Y + 2), "machine:wire");
            uint lamp = TestSim.PlaceMachine(engine, new Cell(c.X + 2, c.Y + 2), "machine:logic_lamp");

            byte red = ColorOf(engine, "red");
            Assert.True(engine.Auto.SetSignalColor(sw, red));
            Assert.True(engine.Auto.SetSignalColor(wire, red));
            Assert.True(engine.Auto.SetSignalColor(lamp, red));

            engine.Tick();
            Assert.False(engine.Auto.SignalAt(lamp));

            TestSim.ToggleMachine(engine, sw);
            for (int i = 0; i < 3; i++) engine.Tick();
            Assert.True(engine.Auto.SignalAt(lamp), "同色通路应把机括信号传到明灯");
        }

        [Fact]
        public void 染色线缆_异色不连通()
        {
            SimEngine engine = TestSim.NewEngine();
            Cell c = TestSim.PlayerCell(engine);
            uint sw = TestSim.PlaceMachine(engine, new Cell(c.X, c.Y + 2), "machine:logic_switch");
            uint redWire = TestSim.PlaceMachine(engine, new Cell(c.X + 1, c.Y + 2), "machine:wire");
            uint blueWire = TestSim.PlaceMachine(engine, new Cell(c.X + 2, c.Y + 2), "machine:wire");
            uint lamp = TestSim.PlaceMachine(engine, new Cell(c.X + 3, c.Y + 2), "machine:logic_lamp");

            byte red = ColorOf(engine, "red");
            byte blue = ColorOf(engine, "blue");
            Assert.True(engine.Auto.SetSignalColor(sw, red));
            Assert.True(engine.Auto.SetSignalColor(redWire, red));
            Assert.True(engine.Auto.SetSignalColor(blueWire, blue));
            Assert.True(engine.Auto.SetSignalColor(lamp, red));

            engine.Tick();
            TestSim.ToggleMachine(engine, sw);
            for (int i = 0; i < 3; i++) engine.Tick();
            Assert.False(engine.Auto.SignalAt(lamp), "红蓝异色不应导通");

            // 同一用例内对照:把蓝线改红后必须导通,证明上面的假不是恒假。
            Assert.True(engine.Auto.SetSignalColor(blueWire, red));
            for (int i = 0; i < 3; i++) engine.Tick();
            Assert.True(engine.Auto.SignalAt(lamp), "改成同色后应导通");
        }

        [Fact]
        public void 染色线缆_存档往返保留颜色()
        {
            string saveRoot = Path.Combine(Path.GetTempPath(), "simcore_b4c1_save_" + System.Guid.NewGuid().ToString("N"));
            try
            {
                SimEngine engine = SimEngine.Create(TestSim.DataDir(), 20261122, saveRoot);
                engine.StartNewGame(new Cell(0, 0), new Cell(40, 0));
                Cell c = TestSim.PlayerCell(engine);
                Cell swCell = new Cell(c.X, c.Y + 2);
                Cell redCell = new Cell(c.X + 1, c.Y + 2);
                Cell lampCell = new Cell(c.X + 2, c.Y + 2);
                Cell blueCell = new Cell(c.X + 1, c.Y + 3);
                uint sw = TestSim.PlaceMachine(engine, swCell, "machine:logic_switch");
                uint redWire = TestSim.PlaceMachine(engine, redCell, "machine:wire");
                uint lamp = TestSim.PlaceMachine(engine, lampCell, "machine:logic_lamp");
                uint blueWire = TestSim.PlaceMachine(engine, blueCell, "machine:wire");

                byte red = ColorOf(engine, "red");
                byte blue = ColorOf(engine, "blue");
                Assert.True(engine.Auto.SetSignalColor(sw, red));
                Assert.True(engine.Auto.SetSignalColor(redWire, red));
                Assert.True(engine.Auto.SetSignalColor(lamp, red));
                Assert.True(engine.Auto.SetSignalColor(blueWire, blue));
                TestSim.ToggleMachine(engine, sw);
                for (int i = 0; i < 3; i++) engine.Tick();
                Assert.True(engine.Auto.SignalAt(lamp));

                Assert.True(engine.SaveGame(1));
                Assert.True(engine.LoadGame(1));

                uint sw2 = engine.Auto.MachineIdAtCell(swCell);
                uint red2 = engine.Auto.MachineIdAtCell(redCell);
                uint lamp2 = engine.Auto.MachineIdAtCell(lampCell);
                uint blue2 = engine.Auto.MachineIdAtCell(blueCell);
                Assert.NotEqual(0u, sw2);
                Assert.NotEqual(0u, red2);
                Assert.NotEqual(0u, lamp2);
                Assert.NotEqual(0u, blue2);
                Assert.Equal(red, engine.Auto.SignalColorOf(sw2));
                Assert.Equal(red, engine.Auto.SignalColorOf(red2));
                Assert.Equal(red, engine.Auto.SignalColorOf(lamp2));
                Assert.Equal(blue, engine.Auto.SignalColorOf(blue2));

                // 读档后连通关系不变:同色通路仍然导通。
                for (int i = 0; i < 3; i++) engine.Tick();
                Assert.True(engine.Auto.SignalAt(lamp2));
            }
            finally
            {
                if (Directory.Exists(saveRoot)) Directory.Delete(saveRoot, true);
            }
        }
    }
}
