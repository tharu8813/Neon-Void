using System;
using System.Collections.Generic;
using NeonVoid.Missions;
using UnityEngine;

namespace NeonVoid.Presentation
{
    public enum AmbientZone { Silent, Hub, Motherboard, Cpu, Gpu, Ram, Ssd, Hdd, Boss }

    /// <summary>One music-bus loop source, lazy cached original waveforms, fade before switching.
    /// No Unity random or gameplay state changes. The boss layer replaces, not adds to, a zone.</summary>
    public sealed class HardwareAmbience : IDisposable
    {
        public const int SampleRate = 22050;
        public const int LoopSeconds = 4;
        public const float Gain = 0.20f;
        public const float FadeSeconds = 0.35f;
        private readonly AudioSource _source;
        private readonly Dictionary<AmbientZone,AudioClip> _clips = new Dictionary<AmbientZone,AudioClip>();
        private float _fade, _volume;
        public AmbientZone Current { get; private set; }

        public HardwareAmbience(GameObject host)
        {
            var child = new GameObject("Hardware ambience");
            child.transform.SetParent(host.transform,false);
            _source = child.AddComponent<AudioSource>();
            _source.playOnAwake=false;
            _source.loop=true;
            _source.spatialBlend=0f;
            _source.volume=0f;
        }

        public static AmbientZone ZoneFor(MissionFlowPhase phase, HardwareId area, AreaProgressPhase progress)
        {
            if (phase == MissionFlowPhase.Hub) return AmbientZone.Hub;
            if (phase == MissionFlowPhase.Motherboard) return AmbientZone.Motherboard;
            if (phase != MissionFlowPhase.InArea || !HardwareIds.IsArea(area)) return AmbientZone.Silent;
            if (progress == AreaProgressPhase.Boss) return AmbientZone.Boss;
            switch(area)
            {
                case HardwareId.Cpu:return AmbientZone.Cpu;
                case HardwareId.Gpu:return AmbientZone.Gpu;
                case HardwareId.Ram:return AmbientZone.Ram;
                case HardwareId.Ssd:return AmbientZone.Ssd;
                case HardwareId.Hdd:return AmbientZone.Hdd;
                default:return AmbientZone.Silent;
            }
        }

        public void SetVolume(float value)
        {
            _volume=Mathf.Clamp01(value);
            if (_source != null) _source.volume=Gain*_volume*_fade;
        }

        public void Update(AmbientZone desired,float volume,float delta)
        {
            if (_source == null) return;
            SetVolume(volume);
            float step=Mathf.Max(0f,delta)/FadeSeconds;
            if (desired != Current)
            {
                _fade=Mathf.MoveTowards(_fade,0f,step);
                if (_fade==0f)
                {
                    _source.Stop();
                    Current=desired;
                    if (desired!=AmbientZone.Silent)
                    {
                        if (!_clips.TryGetValue(desired,out var clip))
                        {
                            clip=Build(desired);
                            _clips.Add(desired,clip);
                        }
                        _source.clip=clip;
                        _source.Play();
                    }
                    else _source.clip=null;
                }
            }
            else if (Current!=AmbientZone.Silent)
                _fade=Mathf.MoveTowards(_fade,1f,step);
            SetVolume(volume);
        }

        public void Stop()
        {
            if (_source!=null) { _source.Stop(); _source.clip=null; _source.volume=0f; }
            _fade=0f; Current=AmbientZone.Silent;
        }

        public void Dispose()
        {
            Stop();
            foreach(var clip in _clips.Values)
                if(clip!=null) UnityEngine.Object.Destroy(clip);
            _clips.Clear();
            if(_source!=null) UnityEngine.Object.Destroy(_source.gameObject);
        }

        // All frequencies are multiples of 1/LoopSeconds, including modulations,
        // so the waveform is periodic across the loop seam.
        public static float[] Samples(AmbientZone zone)
        {
            int length=SampleRate*LoopSeconds;
            var data=new float[length];
            for(int i=0;i<length;i++)
            {
                double t=i/(double)SampleRate;
                double S(double hz)=>Math.Sin(2.0*Math.PI*hz*t);
                double Pulse(double hz)=>Math.Pow(0.5+0.5*S(hz),5);
                double sample;
                switch(zone)
                {
                    case AmbientZone.Hub: sample=.15*S(110)+.08*S(165)+.05*S(220)*(1+.4*S(.25));break;
                    case AmbientZone.Motherboard: sample=.12*S(82.5)+.06*S(247.5)*(1+S(.5));break;
                    case AmbientZone.Cpu: sample=.16*S(120)+.12*S(480)*Pulse(4)+.07*S(720)*Pulse(4);break;
                    case AmbientZone.Gpu: sample=.12*S(90)+.10*S(270)*(1+.6*S(.75))+.05*S(540)*S(1.5);break;
                    case AmbientZone.Ram: sample=.12*S(128)+.10*S(384)*(0.5+0.5*S(1))+.08*S(512)*(0.5-0.5*S(1));break;
                    case AmbientZone.Ssd: sample=.10*S(150)+.10*S(900)*Pulse(8)+.05*S(1200)*Pulse(3);break;
                    case AmbientZone.Hdd: sample=.18*S(60)+.07*S(120)+.08*S(240)*Pulse(2);break;
                    case AmbientZone.Boss: sample=.19*S(55)+.10*S(82.5)*Pulse(2)+.08*S(330)*Pulse(1);break;
                    default:sample=0;break;
                }
                data[i]=(float)sample;
            }
            return data;
        }

        public static AudioClip Build(AmbientZone zone)
        {
            var samples=Samples(zone);
            var clip=AudioClip.Create("NV ambience "+zone,samples.Length,1,SampleRate,false);
            clip.SetData(samples,0);
            return clip;
        }
    }
}
