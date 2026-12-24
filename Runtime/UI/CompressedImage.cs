using System;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;

namespace PreCompressedImageLoader.UI
{
    /// <summary>Owns and destroys the texture and sprite it creates.</summary>
    [RequireComponent(typeof(Image))]
    [DisallowMultipleComponent]
    public class CompressedImage : MonoBehaviour
    {
        private static readonly TextureLoadOptions UiDefaults = new TextureLoadOptions { LoadMipmaps = false };

        [SerializeField, Tooltip("Loaded on Start when set.")]
        private string _url;

        [SerializeField]
        private float _pixelsPerUnit = 100f;

        private Image _image;
        private Texture2D _texture;
        private Sprite _sprite;
        private CancellationTokenSource _cancellation;
        private int _requestId;

        /// <summary>Null means <see cref="CompressedTextureLoader.Default"/>.</summary>
        public CompressedTextureLoader Loader { get; set; }

        /// <summary>Null means defaults without mipmaps, which UI images rarely need.</summary>
        public TextureLoadOptions Options { get; set; }

        public string Url => _url;
        public Texture2D Texture => _texture;
        public bool IsLoading => _cancellation != null;

        private Image Image => _image != null ? _image : _image = GetComponent<Image>();

        /// <summary>Superseded loads don't raise it.</summary>
        public event Action<ImageLoadStatus> LoadCompleted;

        private void Start()
        {
            if (!string.IsNullOrEmpty(_url) && _texture == null && !IsLoading)
            {
                _ = LoadAsync(_url);
            }
        }

        private void OnDestroy()
        {
            Cancel();
            LoadCompleted = null;
            ReleaseTexture();
        }

        /// <summary>Loads the image, replacing the current one. Errors are logged, not thrown.</summary>
        public async Task<ImageLoadStatus> LoadAsync(string url, CancellationToken cancellationToken = default)
        {
            Cancel();
            int id = ++_requestId;
            _url = url;

            var cancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            _cancellation = cancellation;

            var loader = Loader ?? CompressedTextureLoader.Default;
            Texture2D texture;
            try
            {
                texture = await loader.LoadAsync(url, Options ?? UiDefaults, cancellation.Token);
            }
            catch (OperationCanceledException)
            {
                return CompleteLoad(id, cancellation, ImageLoadStatus.Canceled);
            }
            catch (Exception ex)
            {
                if (id == _requestId && this != null)
                {
                    CompressedTextureLog.Logger?.LogException(ex, this);
                }

                return CompleteLoad(id, cancellation, ImageLoadStatus.Failed);
            }

            if (id != _requestId || this == null)
            {
                // Superseded, cleared or destroyed while loading.
                ObjectUtility.Destroy(texture);
                return CompleteLoad(id, cancellation, ImageLoadStatus.Canceled);
            }

            ShowTexture(texture);
            return CompleteLoad(id, cancellation, ImageLoadStatus.Succeeded);
        }

        /// <summary>Stops the current load. The image already shown stays.</summary>
        public void Cancel()
        {
            _cancellation?.Cancel();
        }

        /// <summary>Stops loading and removes the image.</summary>
        public void Clear()
        {
            Cancel();
            _requestId++;
            _url = null;
            ReleaseTexture();
        }

        private void OnLoadCompleted(ImageLoadStatus status)
        {
            LoadCompleted?.Invoke(status);
        }

        private ImageLoadStatus CompleteLoad(int id, CancellationTokenSource cancellation, ImageLoadStatus status)
        {
            if (_cancellation == cancellation)
            {
                _cancellation = null;
            }

            cancellation.Dispose();

            if (id == _requestId && this != null)
            {
                OnLoadCompleted(status);
            }

            return status;
        }

        private void ShowTexture(Texture2D texture)
        {
            ReleaseTexture();

            _texture = texture;
            var rect = new Rect(0, 0, texture.width, texture.height);
            var pivot = new Vector2(0.5f, 0.5f);
            _sprite = Sprite.Create(texture, rect, pivot, _pixelsPerUnit, 0, SpriteMeshType.FullRect);
            _sprite.name = texture.name;

            Image.sprite = _sprite;
        }

        private void ReleaseTexture()
        {
            if (_image != null && _image.sprite == _sprite)
            {
                _image.sprite = null;
            }

            ObjectUtility.Destroy(_sprite);
            ObjectUtility.Destroy(_texture);
            _sprite = null;
            _texture = null;
        }
    }

    public enum ImageLoadStatus
    {
        Succeeded,
        Failed,
        Canceled,
    }
}
