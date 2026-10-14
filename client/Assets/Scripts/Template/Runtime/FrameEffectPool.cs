using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace MiniGameKit
{
    public static class FrameEffectPool
    {
        private const float DefaultFramesPerSecond = 18f;

        private static readonly Dictionary<string, Stack<PooledFrameEffect>> pools = new Dictionary<string, Stack<PooledFrameEffect>>();
        private static readonly Dictionary<PooledFrameEffect, string> activeKeys = new Dictionary<PooledFrameEffect, string>();
        private static Transform worldPoolRoot;
        private static RectTransform uiPoolRoot;

        private static Transform serviceRoot;

        public static void Configure(Transform root)
        {
            if (root == null) throw new System.ArgumentNullException(nameof(root));
            serviceRoot = root;
        }

        public static void Clear()
        {
            foreach (PooledFrameEffect effect in activeKeys.Keys)
                if (effect != null) { effect.gameObject.SetActive(false); Object.Destroy(effect.gameObject); }
            foreach (Stack<PooledFrameEffect> pool in pools.Values)
                foreach (PooledFrameEffect effect in pool)
                    if (effect != null) { effect.gameObject.SetActive(false); Object.Destroy(effect.gameObject); }
            activeKeys.Clear();
            pools.Clear();
            if (worldPoolRoot != null) Object.Destroy(worldPoolRoot.gameObject);
            if (uiPoolRoot != null) Object.Destroy(uiPoolRoot.gameObject);
            worldPoolRoot = null;
            uiPoolRoot = null;
            serviceRoot = null;
        }

        public static PooledFrameEffect PlayWorld(string resourcePath, Vector3 position, float scale, Transform parent = null, int sortingOrder = 30, float framesPerSecond = DefaultFramesPerSecond)
        {
            PooledFrameEffect effect = Rent("world:" + resourcePath, false);
            Transform effectTransform = effect.transform;
            effectTransform.SetParent(parent != null ? parent : WorldPoolRoot(), false);
            effectTransform.position = position;
            effectTransform.localRotation = Quaternion.identity;
            effectTransform.localScale = Vector3.one * Mathf.Max(0.01f, scale);

            SpriteRenderer renderer = effect.GetComponent<SpriteRenderer>();
            if (renderer != null)
            {
                renderer.sortingOrder = sortingOrder;
                renderer.color = Color.white;
            }

            effect.PlayOnce(FrameEffectResourceCache.GetFrames(resourcePath), framesPerSecond, false);
            return effect;
        }

        public static PooledFrameEffect PlayWorldSequence(string poolKey, Vector3 position, float scale, string firstPath, string secondPath, Transform parent = null, int sortingOrder = 30, float framesPerSecond = DefaultFramesPerSecond)
        {
            PooledFrameEffect effect = Rent("world:" + poolKey, false);
            Transform effectTransform = effect.transform;
            effectTransform.SetParent(parent != null ? parent : WorldPoolRoot(), false);
            effectTransform.position = position;
            effectTransform.localRotation = Quaternion.identity;
            effectTransform.localScale = Vector3.one * Mathf.Max(0.01f, scale);

            SpriteRenderer renderer = effect.GetComponent<SpriteRenderer>();
            if (renderer != null)
            {
                renderer.sortingOrder = sortingOrder;
                renderer.color = Color.white;
            }

            effect.PlayOnce(FrameEffectResourceCache.GetCombinedFrames(firstPath, secondPath), framesPerSecond, false);
            return effect;
        }

        public static PooledFrameEffect PlayLoopWorld(string resourcePath, Transform parent, Vector3 localPosition, float scale, int sortingOrder = 30, float framesPerSecond = DefaultFramesPerSecond)
        {
            return PlayLoopWorld(
                resourcePath,
                parent,
                localPosition,
                Quaternion.identity,
                Vector3.one * Mathf.Max(0.01f, scale),
                sortingOrder,
                framesPerSecond);
        }

        public static PooledFrameEffect PlayLoopWorld(string resourcePath, Transform parent, Vector3 localPosition, Quaternion localRotation, Vector3 localScale, int sortingOrder = 30, float framesPerSecond = DefaultFramesPerSecond)
        {
            PooledFrameEffect effect = Rent("world:" + resourcePath, false);
            Transform effectTransform = effect.transform;
            effectTransform.SetParent(parent != null ? parent : WorldPoolRoot(), false);
            effectTransform.localPosition = localPosition;
            effectTransform.localRotation = localRotation;
            effectTransform.localScale = new Vector3(
                Mathf.Max(0.01f, localScale.x),
                Mathf.Max(0.01f, localScale.y),
                Mathf.Max(0.01f, localScale.z));

            SpriteRenderer renderer = effect.GetComponent<SpriteRenderer>();
            if (renderer != null)
            {
                renderer.sortingOrder = sortingOrder;
                renderer.color = Color.white;
            }

            effect.PlayLoop(FrameEffectResourceCache.GetFrames(resourcePath), framesPerSecond, false);
            return effect;
        }

        public static PooledFrameEffect PlayPhasedWorld(string enterPath, string loopPath, string exitPath, Transform parent, Vector3 localPosition, float scale, int sortingOrder = 30, float framesPerSecond = DefaultFramesPerSecond)
        {
            string key = "world:" + enterPath + "|" + loopPath + "|" + exitPath;
            PooledFrameEffect effect = Rent(key, false);
            Transform effectTransform = effect.transform;
            effectTransform.SetParent(parent != null ? parent : WorldPoolRoot(), false);
            effectTransform.localPosition = localPosition;
            effectTransform.localRotation = Quaternion.identity;
            effectTransform.localScale = Vector3.one * Mathf.Max(0.01f, scale);

            SpriteRenderer renderer = effect.GetComponent<SpriteRenderer>();
            if (renderer != null)
            {
                renderer.sortingOrder = sortingOrder;
                renderer.color = Color.white;
            }

            effect.PlayPhased(
                FrameEffectResourceCache.GetFrames(enterPath),
                FrameEffectResourceCache.GetFrames(loopPath),
                FrameEffectResourceCache.GetFrames(exitPath),
                framesPerSecond,
                false);
            return effect;
        }

        public static PooledFrameEffect PlayUi(string resourcePath, RectTransform parent, Vector2 anchoredPosition, Vector2 size, float framesPerSecond = DefaultFramesPerSecond, bool holdLastFrame = false)
        {
            PooledFrameEffect effect = Rent("ui:" + resourcePath, true);
            PrepareUiTransform(effect, parent, anchoredPosition, size);
            effect.PlayOnce(FrameEffectResourceCache.GetFrames(resourcePath), framesPerSecond, true, holdLastFrame);
            return effect;
        }

        public static PooledFrameEffect PlayLoopUi(string resourcePath, RectTransform parent, Vector2 anchoredPosition, Vector2 size, float framesPerSecond = DefaultFramesPerSecond)
        {
            PooledFrameEffect effect = Rent("ui:" + resourcePath, true);
            PrepareUiTransform(effect, parent, anchoredPosition, size);
            effect.PlayLoop(FrameEffectResourceCache.GetFrames(resourcePath), framesPerSecond, true);
            return effect;
        }

        public static void Release(PooledFrameEffect effect)
        {
            if (effect != null)
            {
                effect.ReleaseNow();
            }
        }

        private static PooledFrameEffect Rent(string key, bool ui)
        {
            if (!pools.TryGetValue(key, out Stack<PooledFrameEffect> stack))
            {
                stack = new Stack<PooledFrameEffect>();
                pools[key] = stack;
            }

            PooledFrameEffect effect = null;
            while (stack.Count > 0 && effect == null)
            {
                effect = stack.Pop();
            }

            if (effect == null)
            {
                GameObject instance = ui
                    ? new GameObject("UiFrameEffect", typeof(RectTransform))
                    : new GameObject("WorldFrameEffect");
                effect = instance.AddComponent<PooledFrameEffect>();
            }

            activeKeys[effect] = key;
            effect.gameObject.SetActive(true);
            effect.Configure(ReturnToPool, ui);
            return effect;
        }

        private static void ReturnToPool(PooledFrameEffect effect)
        {
            if (effect == null)
            {
                return;
            }

            if (!activeKeys.TryGetValue(effect, out string key))
            {
                effect.gameObject.SetActive(false);
                return;
            }

            activeKeys.Remove(effect);
            effect.transform.SetParent(key.StartsWith("ui:") ? UiPoolRoot() : WorldPoolRoot(), false);
            effect.gameObject.SetActive(false);

            if (!pools.TryGetValue(key, out Stack<PooledFrameEffect> stack))
            {
                stack = new Stack<PooledFrameEffect>();
                pools[key] = stack;
            }

            stack.Push(effect);
        }

        private static void PrepareUiTransform(PooledFrameEffect effect, RectTransform parent, Vector2 anchoredPosition, Vector2 size)
        {
            RectTransform rect = effect.GetComponent<RectTransform>();
            if (rect == null)
            {
                rect = effect.gameObject.AddComponent<RectTransform>();
            }

            rect.SetParent(parent != null ? parent : UiPoolRoot(), false);
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = anchoredPosition;
            rect.sizeDelta = size;
            rect.localRotation = Quaternion.identity;
            rect.localScale = Vector3.one;

            Image image = effect.GetComponent<Image>();
            if (image != null)
            {
                image.color = Color.white;
                image.raycastTarget = false;
            }
        }

        private static Transform WorldPoolRoot()
        {
            if (worldPoolRoot == null)
            {
                if (serviceRoot == null) throw new System.InvalidOperationException("FrameEffectPool needs the application service root.");
                GameObject root = new GameObject("FrameEffectPool_World");
                root.transform.SetParent(serviceRoot, false);
                worldPoolRoot = root.transform;
            }

            return worldPoolRoot;
        }

        private static RectTransform UiPoolRoot()
        {
            if (uiPoolRoot == null)
            {
                if (serviceRoot == null) throw new System.InvalidOperationException("FrameEffectPool needs the application service root.");
                GameObject root = new GameObject("FrameEffectPool_Ui");
                root.transform.SetParent(serviceRoot, false);
                uiPoolRoot = root.AddComponent<RectTransform>();
            }

            return uiPoolRoot;
        }
    }
}
