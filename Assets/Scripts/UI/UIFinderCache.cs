using System;
using System.Collections.Generic;
using UnityEngine;

namespace ChangPai.UI
{
    /// <summary>
    /// 单个节点的查找缓存：key = 组件类型 + 相对路径。
    /// - 命中已销毁对象时立即失效并重新查找；
    /// - 定时（30 秒）以及每 64 次查找自动清理过期项；
    /// - 作为组件挂在查找根节点上，节点销毁时缓存随对象一起释放，不会跨场景残留。
    /// </summary>
    internal sealed class UIFinderCache : MonoBehaviour
    {
        /// <summary>定时清理间隔（秒）。</summary>
        private const float CleanupInterval = 30f;

        /// <summary>累计查找多少次后顺便清理一次，避免长时间运行缓存无限增长。</summary>
        private const int AccessCleanupInterval = 64;

        private readonly Dictionary<string, Component> _cache =
            new Dictionary<string, Component>(StringComparer.Ordinal);

        private readonly List<string> _expiredKeys = new List<string>();

        private float _nextCleanupTime;
        private int _accessSinceCleanup;

        private void Awake()
        {
            _nextCleanupTime = Time.unscaledTime + CleanupInterval;
        }

        private void Update()
        {
            if (Time.unscaledTime < _nextCleanupTime) return;
            _nextCleanupTime = Time.unscaledTime + CleanupInterval;
            PurgeExpired();
        }

        internal T Find<T>(string path) where T : Component
        {
            string key = typeof(T).FullName + "|" + path;

            if (_cache.TryGetValue(key, out var cached))
            {
                // 目标被销毁时 Unity 对象表现为 null，此时移除并重新查找
                if (cached != null) return cached as T;
                _cache.Remove(key);
            }

            var child = transform.Find(path);
            var found = child != null ? child.GetComponent<T>() : null;
            if (found != null) _cache[key] = found;

            if (++_accessSinceCleanup >= AccessCleanupInterval)
            {
                _accessSinceCleanup = 0;
                PurgeExpired();
            }

            return found;
        }

        internal void Clear()
        {
            _cache.Clear();
            _accessSinceCleanup = 0;
        }

        /// <summary>清理已销毁、或已移出当前节点层级的缓存项，返回清理数量。</summary>
        internal int PurgeExpired()
        {
            if (_cache.Count == 0) return 0;

            _expiredKeys.Clear();
            foreach (var pair in _cache)
            {
                var component = pair.Value;
                if (component == null || !component.transform.IsChildOf(transform))
                    _expiredKeys.Add(pair.Key);
            }

            for (int i = 0; i < _expiredKeys.Count; i++)
                _cache.Remove(_expiredKeys[i]);

            int removed = _expiredKeys.Count;
            _expiredKeys.Clear();
            return removed;
        }
    }
}
