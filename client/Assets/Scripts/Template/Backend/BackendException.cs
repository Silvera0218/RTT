using System;

namespace MiniGameKit.Backend
{
    /// <summary>
    /// 后端返回 <c>ok:false</c>（或本地无法完成请求）时抛出的异常。
    /// <see cref="Err"/> 为服务端错误码，例如 bad_req / bad_platform / empty_code /
    /// token_expired / bad_secret / not_logged_in 等，方便上层按错误码分支处理。
    /// 注意：版本冲突（version_conflict）不通过异常抛出，而是通过
    /// <see cref="DataSetResult.VersionConflict"/> 返回，属于正常业务流程。
    /// </summary>
    public sealed class BackendException : Exception
    {
        /// <summary>服务端错误码（永不为 null，最坏为空串）。</summary>
        public string Err;

        public BackendException(string err)
            : base(string.IsNullOrEmpty(err) ? "backend_error" : err)
        {
            Err = err ?? string.Empty;
        }
    }
}
