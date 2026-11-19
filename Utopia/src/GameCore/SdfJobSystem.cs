using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using SimCore.Infra;

namespace GameCore.World
{
    /// <summary>
    /// C7 工作线程任务系统(08 §8.1)的表现层子集:M0 只跑 SdfCompute。
    ///
    /// <para><b>无锁边界</b>:输入(掩码数组拷贝)不可变入队,输出经
    /// <see cref="ConcurrentQueue{T}"/> 回投主线程,每帧有界排空。
    /// 同区块重复提交只保留最新(M0:结果回投时按 RequestId 作废旧结果);
    /// 工作线程纯数学,不触 Godot API(01 §1.1)。</para>
    /// </summary>
    public sealed class SdfJobSystem : IDisposable
    {
        /// <summary>单区块 SDF 计算结果(主线程消费)。</summary>
        public sealed class JobResult
        {
            public ChunkPos Chunk;
            public long RequestId;
            public byte[] Rgba = Array.Empty<byte>();
            public byte[] EditMask = Array.Empty<byte>();
            public string? Error;
        }

        private readonly struct Job
        {
            public readonly ChunkPos Chunk;
            public readonly long RequestId;
            public readonly byte[] TerrainMask;
            public readonly byte[] EditMask;

            public Job(ChunkPos chunk, long requestId, byte[] terrainMask, byte[] editMask)
            {
                Chunk = chunk;
                RequestId = requestId;
                TerrainMask = terrainMask;
                EditMask = editMask;
            }
        }

        private readonly BlockingCollection<Job> _jobs = new BlockingCollection<Job>();
        private readonly ConcurrentQueue<JobResult> _results = new ConcurrentQueue<JobResult>();
        private readonly ConcurrentDictionary<ChunkPos, long> _latest = new ConcurrentDictionary<ChunkPos, long>();
        private readonly Thread _worker;
        private long _nextId;
        private volatile bool _disposed;

        public SdfJobSystem()
        {
            _worker = new Thread(Loop)
            {
                IsBackground = true,
                Name = "Utopia-SdfWorker",
                Priority = ThreadPriority.BelowNormal,
            };
            _worker.Start();
        }

        /// <summary>提交区块 SDF 计算(掩码会被按引用交给工作线程,调用方不得再修改)。</summary>
        public long Submit(ChunkPos chunk, byte[] terrainMask, byte[] editMask)
        {
            if (_disposed) return 0;
            long id = Interlocked.Increment(ref _nextId);
            _latest[chunk] = id;
            try
            {
                _jobs.Add(new Job(chunk, id, terrainMask, editMask));
            }
            catch (Exception ex) when (ex is InvalidOperationException or ObjectDisposedException)
            {
                // 关闭竞态(CompleteAdding / Dispose):回滚 latest,否则调用方会永久等待不存在的回投。
                _latest.TryRemove(new KeyValuePair<ChunkPos, long>(chunk, id));
                return 0;
            }
            return id;
        }

        /// <summary>该结果是否仍是该区块的最新请求(旧结果作废)。</summary>
        public bool IsLatest(ChunkPos chunk, long requestId)
        {
            return _latest.TryGetValue(chunk, out long id) && id == requestId;
        }

        /// <summary>主线程每帧排空(上限 maxCount,08 §8.1 有界回投)。</summary>
        public int Drain(int maxCount, Action<JobResult> consume)
        {
            int n = 0;
            while (n < maxCount && _results.TryDequeue(out JobResult? r))
            {
                consume(r);
                n++;
            }
            return n;
        }

        private void Loop()
        {
            try
            {
                foreach (Job job in _jobs.GetConsumingEnumerable())
                {
                    if (_disposed) return;
                    var result = new JobResult
                    {
                        Chunk = job.Chunk,
                        RequestId = job.RequestId,
                        EditMask = job.EditMask,
                    };
                    try
                    {
                        var rgba = new byte[SdfField.TextureSize * SdfField.TextureSize * 4];
                        SdfField.ComputeChannelTexture(job.TerrainMask, rgba);
                        result.Rgba = rgba;
                    }
                    catch (Exception ex)
                    {
                        result.Error = ex.GetType().Name + ": " + ex.Message;
                    }
                    _results.Enqueue(result);
                }
            }
            catch (ObjectDisposedException)
            {
                // Dispose 在 worker 仍排队时释放了集合:正常退出路径,不向进程抛未捕获异常。
            }
            catch (InvalidOperationException)
            {
                // CompleteAdding/Dispose 与枚举的竞态;同样按正常退出处理。
            }
        }

        public int Pending => _jobs.Count + _results.Count;

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            try { _jobs.CompleteAdding(); } catch (ObjectDisposedException) { }
            // 给当前区块计算留出完成时间;超时后 worker 的枚举会在 Loop 里捕获
            // ObjectDisposedException,不会把异常抛到进程级。
            _worker.Join(2000);
            try { _jobs.Dispose(); } catch (ObjectDisposedException) { }
        }
    }
}
