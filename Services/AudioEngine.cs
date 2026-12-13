using NAudio.Dsp;
using NAudio.Wave;
using NAudio.CoreAudioApi;
using Complex = NAudio.Dsp.Complex;

namespace VingenCloud.Services;

public sealed class AudioEngine : IDisposable
{
    public const int Bands = 24;
    private const int FftSize = 1024;   // степень двойки
    private const int FftM    = 10;     // log2(1024)

    private readonly object _lock = new();
    private readonly float[] _ring = new float[FftSize];
    private readonly Complex[] _fft = new Complex[FftSize];   // переиспользуемый буфер
    private int _pos;

    private AudioFileReader? _reader;
    private WasapiOut? _out;

    public bool IsPlaying => _out?.PlaybackState == PlaybackState.Playing;

    public TimeSpan Duration => _reader?.TotalTime ?? TimeSpan.Zero;

    public TimeSpan Position
    {
        get => _reader?.CurrentTime ?? TimeSpan.Zero;
        set { if (_reader is not null) _reader.CurrentTime = value; }
    }

    public float Volume
    {
        get => _reader?.Volume ?? 1f;
        set { if (_reader is not null) _reader.Volume = Math.Clamp(value, 0f, 1f); }
    }

    public void Load(string path)
    {
        Stop();

        _reader = new AudioFileReader(path);
        var tap = new TapProvider(_reader, this);

        // Shared-режим + 80 мс буфера: баланс между задержкой и стабильностью
        _out = new WasapiOut(AudioClientShareMode.Shared, 80);
        _out.Init(tap.ToWaveProvider());
    }

    public void Play()  => _out?.Play();
    public void Pause() => _out?.Pause();

    public void Stop()
    {
        _out?.Stop();
        _out?.Dispose();
        _out = null;

        _reader?.Dispose();
        _reader = null;
    }

    /// <summary>
    /// Заполняет массив из 24 полос спектра (0..1).
    /// Вызывать из UI-таймера с ограничением FPS (30 кадров достаточно).
    /// </summary>
    public void GetBands(float[] dest)
    {
        lock (_lock)
        {
            for (int i = 0; i < FftSize; i++)
            {
                // Окно Ханна уменьшает "утечку" спектра
                float w = 0.5f - 0.5f * MathF.Cos(MathF.Tau * i / (FftSize - 1));
                _fft[i].X = _ring[(_pos + i) % FftSize] * w;   // _pos — самый старый сэмпл
                _fft[i].Y = 0;
            }
        }

        FastFourierTransform.FFT(true, FftM, _fft);

        const int half = FftSize / 2;
        for (int b = 0; b < Bands; b++)
        {
            // Логарифмическое распределение полос: низы занимают больше полос
            int lo = Math.Max(1, (int)Math.Pow(half - 1, b / (double)Bands));
            int hi = Math.Max(lo + 1, (int)Math.Pow(half - 1, (b + 1) / (double)Bands));

            float max = 0f;
            for (int k = lo; k < hi && k < half; k++)
            {
                float mag = MathF.Sqrt(_fft[k].X * _fft[k].X + _fft[k].Y * _fft[k].Y)
                            / FftSize * 4f;   // масштаб подобран под типичную громкость музыки
                if (mag > max) max = mag;
            }

            float v = Math.Min(1f, max);
            // Быстрая атака, плавный спад — выглядит живо, но без дёрганья
            dest[b] = v > dest[b] ? v : dest[b] * 0.85f;
        }
    }

    private void Push(float[] buf, int off, int count, int channels)
    {
        lock (_lock)
        {
            // Берём первый канал, для визуалайзера стерео не нужно
            for (int i = 0; i < count; i += channels)
            {
                _ring[_pos] = buf[off + i];
                _pos = (_pos + 1) % FftSize;
            }
        }
    }

    public void Dispose() => Stop();

    /// <summary>Пропускает сэмплы через себя и копирует их для визуалайзера.</summary>
    private sealed class TapProvider : ISampleProvider
    {
        private readonly ISampleProvider _src;
        private readonly AudioEngine _owner;

        public TapProvider(ISampleProvider src, AudioEngine owner)
        {
            _src = src;
            _owner = owner;
        }

        public WaveFormat WaveFormat => _src.WaveFormat;

        public int Read(float[] buffer, int offset, int count)
        {
            int n = _src.Read(buffer, offset, count);
            _owner.Push(buffer, offset, n, _src.WaveFormat.Channels);
            return n;
        }
    }
}
