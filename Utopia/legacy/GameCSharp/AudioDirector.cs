using System;
using System.Collections.Generic;
using Godot;
using SimCore.Infra;

namespace Utopia.Presentation
{
    /// <summary>
    /// 事件驱动音频(07 §7.8):C3 → 音效表;同帧同类型合并,并发上限 8;背景乐独立。
    /// </summary>
    public partial class AudioDirector : Node
    {
        private const int Voices = 8;

        private SimViewBridge _bridge = null!;
        private readonly AudioStreamPlayer[] _players = new AudioStreamPlayer[Voices];
        private AudioStreamPlayer? _music;
        private int _voice;

        private AudioStream? _slash;
        private AudioStream? _hit;
        private AudioStream? _fireball;
        private AudioStream? _coin;
        private AudioStream? _pickup;
        private AudioStream? _heal;
        private AudioStream? _levelup;
        private AudioStream? _gameover;

        private readonly HashSet<string> _playedThisFrame = new HashSet<string>();

        public void Initialize(SimViewBridge bridge)
        {
            _bridge = bridge;
            ProcessPriority = 15;
            for (int i = 0; i < Voices; i++)
            {
                var p = new AudioStreamPlayer { VolumeDb = -8f };
                AddChild(p);
                _players[i] = p;
            }

            _slash = Load("slash");
            _hit = Load("hit");
            _fireball = Load("fireball");
            _coin = Load("coin");
            _pickup = Load("pickup");
            _heal = Load("heal");
            _levelup = Load("levelup");
            _gameover = Load("gameover");

            var theme = GD.Load<AudioStream>("res://assets/audio/theme.ogg");
            if (theme is AudioStreamOggVorbis ogg) ogg.Loop = true;
            _music = new AudioStreamPlayer { Stream = theme, VolumeDb = -16f };
            AddChild(_music);
            _music.Play();

            bridge.WorldReset += () => _playedThisFrame.Clear();
        }

        private static AudioStream? Load(string name) => GD.Load<AudioStream>($"res://assets/audio/{name}.wav");

        public override void _Process(double delta)
        {
            if (_bridge?.Engine == null) return;
            _playedThisFrame.Clear();

            foreach (PresentationEvent ev in _bridge.Events)
            {
                switch (ev.Kind)
                {
                    case PresentationEventKind.Hit:
                        Play(_playedThisFrame.Add("hit") ? _hit : null);
                        if (ev.Crit) PlayOnce("crit", _slash);
                        break;
                    case PresentationEventKind.SkillCast:
                        PlayOnce("fireball", _fireball);
                        break;
                    case PresentationEventKind.ProjectileHit:
                        PlayOnce("projhit", _hit);
                        break;
                    case PresentationEventKind.ItemTransferred:
                        if (ev.Target.Value == _bridge.PlayerId.Value)
                            PlayOnce("coin", _coin);
                        break;
                    case PresentationEventKind.Gathered:
                        PlayOnce("gather", _pickup);
                        break;
                    case PresentationEventKind.LevelUp:
                        PlayOnce("levelup", _levelup);
                        break;
                    case PresentationEventKind.Death:
                        if (ev.Target.Value == _bridge.PlayerId.Value)
                            PlayOnce("gameover", _gameover);
                        break;
                }
            }

            // 音乐随玩家死亡暂停
            if (_music != null)
            {
                if (!_bridge.PlayerAlive && _music.Playing) _music.Stop();
                else if (_bridge.PlayerAlive && !_music.Playing && _gameover != null) _music.Play();
            }
        }

        private void PlayOnce(string key, AudioStream? stream)
        {
            if (_playedThisFrame.Add(key)) Play(stream);
        }

        private void Play(AudioStream? stream)
        {
            if (stream == null) return;
            AudioStreamPlayer p = _players[_voice];
            _voice = (_voice + 1) % Voices;
            p.Stop();
            p.Stream = stream;
            p.Play();
        }
    }
}
