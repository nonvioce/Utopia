using System;
using System.Collections.Generic;
using System.IO;
using Funfun.Sim;
using Funfun.Sim.Commands;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.State;
using Funfun.Game.Assets;
using Funfun.Game.Audio;
using Godot;

namespace Funfun.Game.App;

public partial class Main
{
    /// <summary>
    /// 第 33 批 smoke：剧情。
    /// 由 RunSmoke 调用，断言与报告文本原样搬自 Main.Smoke.cs。
    /// </summary>
    private bool RunStorySmoke(ISimulation live, out string report)
    {
        // 第 33 批 smoke：剧情（由 RunSmoke 调用，断言与报告文本原样搬自 Main.Smoke.cs）。
        int storyContentCount = live.Content.Stories.Count;
        live.Content.Stories.TryGet("festival_invite", out StoryDef? festivalDef, out int festivalHandle);
        live.Content.Stories.TryGet("star_letter", out StoryDef? starDef, out int starHandle);
        bool storyContentOk = storyContentCount == 2
            && festivalDef is not null
            && starDef is not null
            && festivalDef.Nodes.Count == 1
            && festivalDef.Choices.Count == 2
            && !string.IsNullOrEmpty(festivalDef.Body);

        int startedStories = 0;
        StoryState festivalState = default;
        bool festivalActive = false;
        foreach (EntityId entity in live.World.EntitiesWith<StoryState>())
        {
            StoryState state = live.World.Get<StoryState>(entity);
            startedStories++;
            if (state.StoryHandle == festivalHandle)
            {
                festivalState = state;
                festivalActive = true;
            }
        }

        bool storyInitialOk = festivalActive
            && !festivalState.Resolved
            && festivalState.NodeIndex == 0
            && festivalState.ChoiceIndex == -1
            && startedStories >= 1;

        _hud.OpenStories();
        bool storyPanelOk = _hud.StoryPanelOpen
            && _hud.StoryRowCount == startedStories
            && _hud.StoryRowText("festival_invite").Contains("丰收节邀请", StringComparison.Ordinal)
            && _hud.StoryRowText("festival_invite").Contains("村长托人", StringComparison.Ordinal)
            && _hud.StoryChoiceCount("festival_invite") == 2
            && _hud.StoryChoiceEnabled("festival_invite", 0)
            && _hud.StoryChoiceEnabled("festival_invite", 1);
        bool storyFailuresOk = live.Validate(new ChooseStory("no_such_story", 0)).Error
                == CommandError.UnknownContent
            && live.Validate(new ChooseStory("festival_invite", -1)).Error
                == CommandError.InvalidChoice
            && live.Validate(new ChooseStory("festival_invite", 9)).Error
                == CommandError.InvalidChoice;

        int storyChoiceEvents = 0;
        int storyResolvedEvents = 0;
        int storyLastNode = -1;
        int storyLastChoice = -1;
        long storyLastGold = 0;
        int storyGiftHandle = -1;
        int storyGiftUnits = 0;
        int storyWateredPlots = 0;
        void OnStoryChoiceMade(
            int storyHandle,
            int nodeIndex,
            int choiceIndex,
            long goldDelta,
            int giftCropHandle,
            int giftUnits,
            int wateredPlots)
        {
            if (storyHandle != festivalHandle)
            {
                return;
            }

            storyChoiceEvents++;
            storyLastNode = nodeIndex;
            storyLastChoice = choiceIndex;
            storyLastGold = goldDelta;
            storyGiftHandle = giftCropHandle;
            storyGiftUnits = giftUnits;
            storyWateredPlots = wateredPlots;
        }

        void OnStoryResolved(int storyHandle)
        {
            if (storyHandle == festivalHandle)
            {
                storyResolvedEvents++;
            }
        }

        live.Content.Crops.TryGetHandle("carrot", out int storyCarrotHandle);
        int carrotBeforeGift = live.Rules.Inventory.CountUnits(storyCarrotHandle);
        long storyGoldBefore = GoldOf(live);
        _simHost.StoryChoiceMade += OnStoryChoiceMade;
        _simHost.StoryResolved += OnStoryResolved;
        _hud.PressStoryChoice("festival_invite", 0);
        bool storyNodeOk = festivalActive
            && live.Validate(new ChooseStory("festival_invite", 0)).IsSuccess
            && _hud.StoryRowText("festival_invite").Contains("集市上忙到傍晚", StringComparison.Ordinal)
            && _hud.StoryRowText("festival_invite").Contains("进行中", StringComparison.Ordinal)
            && _hud.StoryChoiceCount("festival_invite") == 2;
        _hud.PressStoryChoice("festival_invite", 0);
        _simHost.StoryChoiceMade -= OnStoryChoiceMade;
        _simHost.StoryResolved -= OnStoryResolved;
        int carrotAfterGift = live.Rules.Inventory.CountUnits(storyCarrotHandle);
        long storyGoldAfter = GoldOf(live);

        StoryState festivalAfter = default;
        foreach (EntityId entity in live.World.EntitiesWith<StoryState>())
        {
            StoryState state = live.World.Get<StoryState>(entity);
            if (state.StoryHandle == festivalHandle)
            {
                festivalAfter = state;
            }
        }

        bool storyChoiceOk = storyNodeOk
            && storyChoiceEvents == 2
            && storyResolvedEvents == 1
            && storyLastNode == 1
            && storyLastChoice == 0
            && storyLastGold == 120
            && storyGiftHandle == storyCarrotHandle
            && storyGiftUnits == 2
            && storyGoldAfter - storyGoldBefore == 120
            && carrotAfterGift - carrotBeforeGift == 2
            && festivalAfter.Resolved
            && festivalAfter.NodeIndex == 1
            && festivalAfter.ChoiceIndex == 0
            && _hud.StoryRowText("festival_invite").Contains("已结束", StringComparison.Ordinal)
            && !_hud.StoryChoiceEnabled("festival_invite", 0)
            && live.Validate(new ChooseStory("festival_invite", 0)).Error
                == CommandError.StoryResolved;
        int choiceEventsBeforeLockedPress = storyChoiceEvents;
        _hud.PressStoryChoice("festival_invite", 0);
        bool storyLockedOk = storyChoiceEvents == choiceEventsBeforeLockedPress;

        bool storySaveOk = false;
        if (_factory is not null && _content is not null)
        {
            SimulationLoadResult storyLoaded = _factory.Load(
                _content,
                live.Save(),
                DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            if (storyLoaded.IsSuccess && storyLoaded.Simulation is not null)
            {
                StoryState loadedFestival = default;
                bool loadedFestivalFound = false;
                int loadedStories = 0;
                foreach (EntityId entity in storyLoaded.Simulation.World.EntitiesWith<StoryState>())
                {
                    StoryState state = storyLoaded.Simulation.World.Get<StoryState>(entity);
                    loadedStories++;
                    if (state.StoryHandle == festivalHandle)
                    {
                        loadedFestival = state;
                        loadedFestivalFound = true;
                    }
                }

                storySaveOk = loadedFestivalFound
                    && loadedStories == startedStories
                    && loadedFestival.Resolved
                    && loadedFestival.NodeIndex == 1
                    && loadedFestival.ChoiceIndex == 0;
            }
        }

        bool storyMonthOk = false;
        if (_factory is not null && _content is not null)
        {
            ISimulation monthStory = _factory.CreateNew(
                _content,
                new NewGameOptions(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()));
            bool starBefore = false;
            foreach (EntityId entity in monthStory.World.EntitiesWith<StoryState>())
            {
                if (monthStory.World.Get<StoryState>(entity).StoryHandle == starHandle)
                {
                    starBefore = true;
                }
            }

            CommandError notYet = monthStory.Validate(new ChooseStory("star_letter", 0)).Error;
            monthStory.DrainEvents();
            long toNextMonth = monthStory.Calendar.TicksPerMonth
                - monthStory.Tick % monthStory.Calendar.TicksPerMonth;
            monthStory.Step((int)toNextMonth);
            int starAvailableEvents = 0;
            IReadOnlyList<ISimEvent> monthStoryEvents = monthStory.DrainEvents();
            for (int i = 0; i < monthStoryEvents.Count; i++)
            {
                if (monthStoryEvents[i] is Funfun.Sim.Events.StoryAvailable available
                    && available.StoryHandle == starHandle)
                {
                    starAvailableEvents++;
                }
            }

            StoryState starState = default;
            bool starAfter = false;
            foreach (EntityId entity in monthStory.World.EntitiesWith<StoryState>())
            {
                StoryState state = monthStory.World.Get<StoryState>(entity);
                if (state.StoryHandle == starHandle)
                {
                    starState = state;
                    starAfter = true;
                }
            }

            storyMonthOk = !starBefore
                && notYet == CommandError.StoryNotAvailable
                && starAvailableEvents == 1
                && starAfter
                && !starState.Resolved
                && starState.NodeIndex == 0
                && monthStory.Validate(new ChooseStory("star_letter", 0)).IsSuccess;
        }

        bool storyWaterOk = false;
        bool storyTruncateOk = false;
        if (_factory is not null && _content is not null)
        {
            ISimulation waterStory = _factory.CreateNew(
                _content,
                new NewGameOptions(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()));
            waterStory.DrainEvents();
            int cropsBeforeWater = waterStory.World.Count<Crop>();
            CommandResult waterResult = waterStory.Execute(new ChooseStory("festival_invite", 1));
            Funfun.Sim.Events.RewardSummary waterReward = default;
            bool waterResolved = false;
            IReadOnlyList<ISimEvent> waterEvents = waterStory.DrainEvents();
            for (int i = 0; i < waterEvents.Count; i++)
            {
                if (waterEvents[i] is Funfun.Sim.Events.StoryChoiceMade made)
                {
                    waterReward = made.Reward;
                }
                else if (waterEvents[i] is Funfun.Sim.Events.StoryResolved)
                {
                    waterResolved = true;
                }
            }

            bool allWatered = cropsBeforeWater > 0;
            foreach (EntityId entity in waterStory.World.EntitiesWith<Crop>())
            {
                Crop crop = waterStory.World.Get<Crop>(entity);
                allWatered &= crop.Water == waterStory.Content.Constants.WaterMax
                    && crop.DryTicks == 0
                    && crop.FloodTicks == 0;
            }

            storyWaterOk = waterResult.IsSuccess
                && waterResult.GoldDelta == 30
                && waterResult.Amount == 1
                && waterResolved
                && waterReward.GoldDelta == 30
                && waterReward.WateredPlots == cropsBeforeWater
                && allWatered;

            ISimulation truncateStory = _factory.CreateNew(
                _content,
                new NewGameOptions(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()));
            truncateStory.DrainEvents();
            long startGold = GoldOf(truncateStory);
            truncateStory.Execute(new GrantGold(-(startGold - 40)));
            truncateStory.Execute(new ChooseStory("festival_invite", 0));
            long beforeChoice = GoldOf(truncateStory);
            CommandResult truncateResult = truncateStory.Execute(new ChooseStory("festival_invite", 1));
            Funfun.Sim.Events.RewardSummary truncateReward = default;
            bool truncateResolved = false;
            IReadOnlyList<ISimEvent> truncateEvents = truncateStory.DrainEvents();
            for (int i = 0; i < truncateEvents.Count; i++)
            {
                if (truncateEvents[i] is Funfun.Sim.Events.StoryChoiceMade made)
                {
                    truncateReward = made.Reward;
                }
                else if (truncateEvents[i] is Funfun.Sim.Events.StoryResolved)
                {
                    truncateResolved = true;
                }
            }

            storyTruncateOk = beforeChoice == 40
                && truncateResult.IsSuccess
                && truncateResult.GoldDelta == -40
                && truncateResult.Amount == 1
                && truncateResolved
                && truncateReward.GoldDelta == -40
                && GoldOf(truncateStory) == 0;
        }

        _hud.CloseStory();
        bool storiesAllOk = storyContentOk
            && storyInitialOk
            && storyPanelOk
            && storyFailuresOk
            && storyChoiceOk
            && storyLockedOk
            && storySaveOk
            && storyMonthOk
            && storyWaterOk
            && storyTruncateOk;
        report = "story: count=" + storyContentCount
            + " started=" + startedStories
            + " rows=@b77_story_rows@"
            + " initialOk=" + storyInitialOk + " panelOk=" + storyPanelOk
            + " failuresOk=" + storyFailuresOk + "\n"
            + "storyChoice: events=" + storyChoiceEvents + "/" + storyResolvedEvents
            + " node=" + storyLastNode + " choice=" + storyLastChoice
            + " goldDelta=" + storyLastGold
            + " gift=" + storyGiftHandle + "x" + storyGiftUnits
            + " watered=" + storyWateredPlots
            + " nodeOk=" + storyNodeOk + " choiceOk=" + storyChoiceOk
            + " lockedOk=" + storyLockedOk + " saveOk=" + storySaveOk + "\n"
            + "storyMonth: ok=" + storyMonthOk
            + " waterOk=" + storyWaterOk + " truncateOk=" + storyTruncateOk
            + " allOk=" + storiesAllOk + "\n";
        return storiesAllOk;
    }

    /// <summary>
    /// 第 35 批 smoke：音频与音量。
    /// 由 RunSmoke 调用，断言与报告文本原样搬自 Main.Smoke.cs。
    /// </summary>
    private bool RunAudioSmoke(ISimulation live, out string report)
    {
        // 第 35 批 smoke：音频与音量（由 RunSmoke 调用，断言与报告文本原样搬自 Main.Smoke.cs）。

        int audioMasterIndex = AudioServer.GetBusIndex(AudioService.MasterBus);
        int audioSfxIndex = AudioServer.GetBusIndex(AudioService.SfxBus);
        int audioMusicIndex = AudioServer.GetBusIndex(AudioService.MusicBus);
        bool audioBusesOk = audioMasterIndex >= 0 && audioSfxIndex >= 0 && audioMusicIndex >= 0;
        bool audioStreamsOk = _audioService.HasSoundStreams && _audioService.SfxPlayersOnBus
            && _audioService.BgmOnMusicBus && _audioService.RainOnSfxBus;
        bool renderNight = _tint.IsNightNow;
        bool renderRain = _tint.IsRainNow;
        bool audioDbConvOk = Mathf.Abs(
                AudioService.VolumeToBusDb(0.35f) - Mathf.LinearToDb(0.35f)) < 0.001f
            && Mathf.Abs(AudioService.VolumeToBusDb(1f)) < 0.001f
            && AudioService.VolumeToBusDb(0f) <= AudioService.SilentDb + 1f;

        string audioSettingsPath = _audioService.SettingsFilePath;
        string? audioSettingsBackup = File.Exists(audioSettingsPath)
            ? File.ReadAllText(audioSettingsPath)
            : null;

        _hud.SetAudioVolume(AudioService.MasterBus, 0.35f);
        _hud.SetAudioVolume(AudioService.SfxBus, 0.45f);
        _hud.SetAudioVolume(AudioService.MusicBus, 0.25f);
        _hud.SetMute(false);
        _audioService.FlushSave();

        bool audioFileOk = _audioService.TryReadSavedVolumes(
            out float savedMaster,
            out float savedSfx,
            out float savedMusic)
            && Mathf.Abs(savedMaster - 0.35f) < 0.001f
            && Mathf.Abs(savedSfx - 0.45f) < 0.001f
            && Mathf.Abs(savedMusic - 0.25f) < 0.001f;

        // 把总线先拉回 0 dB，再从文件 reload：证明恢复走的是 settings.json。
        if (audioMasterIndex >= 0)
        {
            AudioServer.SetBusVolumeDb(audioMasterIndex, 0f);
        }

        if (audioSfxIndex >= 0)
        {
            AudioServer.SetBusVolumeDb(audioSfxIndex, 0f);
        }

        if (audioMusicIndex >= 0)
        {
            AudioServer.SetBusVolumeDb(audioMusicIndex, 0f);
        }

        _audioService.ReloadSettings();
        bool audioReloadOk = audioBusesOk
            && Mathf.Abs(
                AudioServer.GetBusVolumeDb(audioMasterIndex) - Mathf.LinearToDb(0.35f)) < 0.01f
            && Mathf.Abs(AudioServer.GetBusVolumeDb(audioSfxIndex) - Mathf.LinearToDb(0.45f)) < 0.01f
            && Mathf.Abs(AudioServer.GetBusVolumeDb(audioMusicIndex) - Mathf.LinearToDb(0.25f)) < 0.01f;

        // 音量 0 必须是静默：SFX 总线落到 -80 dB 的实用静音底。
        _hud.SetAudioVolume(AudioService.SfxBus, 0f);
        bool audioSilentOk = audioSfxIndex >= 0
            && AudioServer.GetBusVolumeDb(audioSfxIndex) <= -79f;
        _hud.SetAudioVolume(AudioService.SfxBus, 0.45f);
        bool audioConfirmOk = _audioService.ConfirmReady;
        bool audioSlidersOk = Mathf.Abs(_hud.MasterVolumeValue - 0.35f) < 0.001f
            && Mathf.Abs(_hud.SfxVolumeValue - 0.45f) < 0.001f
            && Mathf.Abs(_hud.MusicVolumeValue - 0.25f) < 0.001f
            && _hud.VolumeText(AudioService.MasterBus) == "35%"
            && _hud.VolumeText(AudioService.SfxBus) == "45%"
            && _hud.VolumeText(AudioService.MusicBus) == "25%";

        // 静音开关：UI 翻转 → 总线 mute + 释放 BGM/雨声流 → 落盘 → reload 恢复 → 取消静音。
        _hud.PressMuteToggle();
        bool audioMuteOnOk = _audioService.Muted
            && audioMasterIndex >= 0
            && AudioServer.IsBusMute(audioMasterIndex)
            && _hud.MutedEnabled
            && _hud.MuteText == "静音：开"
            && !_audioService.BgmLoaded
            && !_audioService.BgmPlaying
            && !_audioService.RainLoaded
            && !_audioService.RainPlaying;
        _audioService.FlushSave();
        bool audioMuteFileOk = _audioService.TryReadSavedMuted(out bool savedMutedOn)
            && savedMutedOn;
        if (audioMasterIndex >= 0)
        {
            AudioServer.SetBusMute(audioMasterIndex, false);
        }

        _audioService.ReloadSettings();
        _hud.BindMuted(_audioService.Muted);
        bool audioMuteReloadOk = _audioService.Muted
            && audioMasterIndex >= 0
            && AudioServer.IsBusMute(audioMasterIndex)
            && !_audioService.BgmLoaded
            && !_audioService.RainLoaded;
        _hud.PressMuteToggle();
        bool audioMuteOffOk = !_audioService.Muted
            && audioMasterIndex >= 0
            && !AudioServer.IsBusMute(audioMasterIndex)
            && !_hud.MutedEnabled
            && _hud.MuteText == "静音：关";

        // 昼夜 BGM 与雨天环境音：先定到白昼晴天，再切夜晚+雨天验证 1s 交叉淡入淡出。
        _audioService.SetAtmosphere(false, false);
        _audioService.AdvanceCrossfade(AudioService.CrossfadeSeconds);
        bool audioBgmDayOk = _audioService.ActiveBgmKey == AudioService.BgmDayKey
            && _audioService.BgmLoaded
            && _audioService.BgmPlaying
            && _audioService.LoadedBgmStreamsLooping
            && _audioService.CurrentBgmName == ResourceCatalog.BgmDayDisplayName
            && _hud.BgmText == "当前音乐：" + ResourceCatalog.BgmDayDisplayName;

        _audioService.SetAtmosphere(true, true);
        bool audioCrossStartOk = _audioService.Crossfading
            && _audioService.CrossfadeFromKey == AudioService.BgmDayKey
            && _audioService.CrossfadeToKey == AudioService.BgmNightKey
            && _audioService.ActiveBgmKey == AudioService.BgmNightKey
            && _audioService.LoadedBgmPlayers == 2
            && Mathf.Abs(_audioService.CurrentBgmGainDb - AudioService.SilentDb) < 0.01f
            && Mathf.Abs(_audioService.FadingOutBgmGainDb) < 0.01f
            && _hud.BgmText == "当前音乐：" + ResourceCatalog.BgmNightDisplayName
            && _audioService.RainLoaded
            && _audioService.RainPlaying
            && _audioService.RainStreamLooping;

        _audioService.AdvanceCrossfade(0.5f);
        bool audioCrossMidOk = _audioService.Crossfading
            && Mathf.Abs(_audioService.CrossfadeProgress - 0.5f) < 0.02f
            && _audioService.CurrentBgmGainDb < -1f
            && _audioService.CurrentBgmGainDb > -12f
            && _audioService.FadingOutBgmGainDb < -1f
            && _audioService.FadingOutBgmGainDb > -12f
            && _audioService.LoadedBgmPlayers == 2;

        _audioService.AdvanceCrossfade(0.5f);
        bool audioCrossDoneOk = !_audioService.Crossfading
            && _audioService.ActiveBgmKey == AudioService.BgmNightKey
            && _audioService.LoadedBgmPlayers == 1
            && Mathf.Abs(_audioService.CurrentBgmGainDb) < 0.01f
            && _audioService.BgmPlaying
            && !ResourceCatalog.Instance.IsBgmDayLoaded
            && ResourceCatalog.Instance.IsBgmNightLoaded;

        // 音量 0 不加载/不驻留：Music 0 释放 BGM 但雨声仍在；SFX 0 释放雨声。
        _hud.SetAudioVolume(AudioService.MusicBus, 0f);
        bool audioBgmZeroOk = !_audioService.BgmLoaded
            && !_audioService.BgmPlaying
            && !ResourceCatalog.Instance.IsBgmNightLoaded
            && _audioService.RainLoaded
            && _audioService.RainPlaying;
        _hud.SetAudioVolume(AudioService.SfxBus, 0f);
        bool audioRainZeroOk = !_audioService.RainLoaded
            && !_audioService.RainPlaying
            && !ResourceCatalog.Instance.IsRainLoaded;
        _hud.SetAudioVolume(AudioService.MusicBus, 0.25f);
        _hud.SetAudioVolume(AudioService.SfxBus, 0.45f);
        bool audioRestoreAudibleOk = _audioService.BgmLoaded
            && _audioService.BgmPlaying
            && _audioService.RainLoaded
            && _audioService.RainPlaying;
        bool audioMuteOk = audioMuteOnOk && audioMuteFileOk && audioMuteReloadOk && audioMuteOffOk;
        bool audioBgmOk = audioBgmDayOk && audioCrossStartOk && audioCrossMidOk
            && audioCrossDoneOk && audioBgmZeroOk && audioRainZeroOk
            && audioRestoreAudibleOk;

        // 重置默认：滑条、百分比与静音回到 AudioService 常量，经同一信号链路落盘/重载后一致。
        _hud.SetMute(true);
        _hud.PressResetAudio();
        bool audioResetMuteOk = !_audioService.Muted
            && audioMasterIndex >= 0
            && !AudioServer.IsBusMute(audioMasterIndex)
            && !_hud.MutedEnabled
            && _hud.MuteText == "静音：关";
        bool audioResetSlidersOk =
            Mathf.Abs(_hud.MasterVolumeValue - AudioService.DefaultMaster) < 0.001f
            && Mathf.Abs(_hud.SfxVolumeValue - AudioService.DefaultSfx) < 0.001f
            && Mathf.Abs(_hud.MusicVolumeValue - AudioService.DefaultMusic) < 0.001f
            && _hud.VolumeText(AudioService.MasterBus) == "80%"
            && _hud.VolumeText(AudioService.SfxBus) == "80%"
            && _hud.VolumeText(AudioService.MusicBus) == "50%";
        _audioService.FlushSave();
        bool audioResetFileOk = _audioService.TryReadSavedVolumes(
                out float resetMaster,
                out float resetSfx,
                out float resetMusic)
            && Mathf.Abs(resetMaster - AudioService.DefaultMaster) < 0.001f
            && Mathf.Abs(resetSfx - AudioService.DefaultSfx) < 0.001f
            && Mathf.Abs(resetMusic - AudioService.DefaultMusic) < 0.001f
            && _audioService.TryReadSavedMuted(out bool resetMuted)
            && !resetMuted;

        if (audioMasterIndex >= 0)
        {
            AudioServer.SetBusVolumeDb(audioMasterIndex, 0f);
        }

        if (audioSfxIndex >= 0)
        {
            AudioServer.SetBusVolumeDb(audioSfxIndex, 0f);
        }

        if (audioMusicIndex >= 0)
        {
            AudioServer.SetBusVolumeDb(audioMusicIndex, 0f);
        }

        _audioService.ReloadSettings();
        bool audioResetReloadOk = audioBusesOk
            && Mathf.Abs(
                AudioServer.GetBusVolumeDb(audioMasterIndex)
                - Mathf.LinearToDb(AudioService.DefaultMaster)) < 0.01f
            && Mathf.Abs(
                AudioServer.GetBusVolumeDb(audioSfxIndex)
                - Mathf.LinearToDb(AudioService.DefaultSfx)) < 0.01f
            && Mathf.Abs(
                AudioServer.GetBusVolumeDb(audioMusicIndex)
                - Mathf.LinearToDb(AudioService.DefaultMusic)) < 0.01f
            && Mathf.Abs(_audioService.MasterVolume - AudioService.DefaultMaster) < 0.001f
            && Mathf.Abs(_audioService.SfxVolume - AudioService.DefaultSfx) < 0.001f
            && Mathf.Abs(_audioService.MusicVolume - AudioService.DefaultMusic) < 0.001f;

        // 重复点击已默认值：不出错，滑条/标签/文件保持默认。
        _hud.PressResetAudio();
        _audioService.FlushSave();
        bool audioResetRepeatOk =
            Mathf.Abs(_hud.MasterVolumeValue - AudioService.DefaultMaster) < 0.001f
            && Mathf.Abs(_hud.SfxVolumeValue - AudioService.DefaultSfx) < 0.001f
            && Mathf.Abs(_hud.MusicVolumeValue - AudioService.DefaultMusic) < 0.001f
            && _hud.VolumeText(AudioService.MasterBus) == "80%"
            && _hud.VolumeText(AudioService.SfxBus) == "80%"
            && _hud.VolumeText(AudioService.MusicBus) == "50%"
            && _audioService.TryReadSavedVolumes(
                out float repeatMaster,
                out float repeatSfx,
                out float repeatMusic)
            && Mathf.Abs(repeatMaster - AudioService.DefaultMaster) < 0.001f
            && Mathf.Abs(repeatSfx - AudioService.DefaultSfx) < 0.001f
            && Mathf.Abs(repeatMusic - AudioService.DefaultMusic) < 0.001f;
        bool audioResetOk = audioResetMuteOk && audioResetSlidersOk && audioResetFileOk
            && audioResetReloadOk && audioResetRepeatOk;

        // 恢复 smoke 前的用户设置，避免在本机用户目录留下 35/45/25。
        if (audioSettingsBackup is not null)
        {
            File.WriteAllText(audioSettingsPath, audioSettingsBackup);
        }
        else if (File.Exists(audioSettingsPath))
        {
            File.Delete(audioSettingsPath);
        }

        _audioService.ReloadSettings();
        _hud.BindAudio(
            _audioService.MasterVolume,
            _audioService.SfxVolume,
            _audioService.MusicVolume);
        _hud.BindMuted(_audioService.Muted);
        _audioService.SetAtmosphere(renderNight, renderRain);
        _audioService.AdvanceCrossfade(AudioService.CrossfadeSeconds);
        _hud.SetBgmName(_audioService.CurrentBgmName);
        bool audioAllOk = audioBusesOk && audioStreamsOk && audioFileOk
            && audioReloadOk && audioSlidersOk && audioSilentOk && audioConfirmOk
            && audioDbConvOk && audioMuteOk && audioBgmOk && audioResetOk;
        report = "audio: buses=" + audioBusesOk + "(" + audioMasterIndex + "/"
            + audioSfxIndex + "/" + audioMusicIndex + ")"
            + " streams=" + audioStreamsOk
            + " file=" + audioFileOk
            + " saved=" + savedMaster.ToString("0.00") + "/"
            + savedSfx.ToString("0.00") + "/" + savedMusic.ToString("0.00")
            + " reload=" + audioReloadOk
            + " sliders=" + audioSlidersOk
            + " silent=" + audioSilentOk
            + " confirm=" + audioConfirmOk
            + " dbConv=" + audioDbConvOk
            + " mute=" + audioMuteOk
            + "(on=" + audioMuteOnOk + " file=" + audioMuteFileOk
            + " reload=" + audioMuteReloadOk + " off=" + audioMuteOffOk + ")"
            + " bgm=" + audioBgmOk
            + "(day=" + audioBgmDayOk
            + " crossStart=" + audioCrossStartOk
            + " crossMid=" + audioCrossMidOk
            + " crossDone=" + audioCrossDoneOk
            + " bgmZero=" + audioBgmZeroOk
            + " rainZero=" + audioRainZeroOk
            + " restore=" + audioRestoreAudibleOk + ")"
            + " reset=" + audioResetOk
            + "(mute=" + audioResetMuteOk
            + " sliders=" + audioResetSlidersOk
            + " file=" + audioResetFileOk
            + " reload=" + audioResetReloadOk
            + " repeat=" + audioResetRepeatOk + ")"
            + " allOk=" + audioAllOk + "\n";
        return audioAllOk;
    }
}
