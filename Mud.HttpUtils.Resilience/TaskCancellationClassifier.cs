// -----------------------------------------------------------------------
//  作者：Mud Studio  版权所有 (c) Mud Studio 2026
//  Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规的要求。
//  Mud.HttpUtils 项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
// -----------------------------------------------------------------------

namespace Mud.HttpUtils.Resilience
{
    /// <summary>
    /// 以异常形态判定取消类别。
    /// </summary>
    /// <remarks>
    /// 平台超时的取消异常 inner 为 <see cref="TimeoutException"/>，用户取消的 inner 为
    /// <see cref="TaskCanceledException"/>；策略谓词无法取得调用方令牌，故仅用形态判定。
    /// netstandard2.0 无稳定 inner 特征，平台超时按不重试处理。
    /// </remarks>
    internal static class TaskCancellationClassifier
    {
        public enum Category
        {
            /// <summary>调用方令牌已触发（用户取消）。</summary>
            UserCancelled,
            /// <summary>平台超时（net5+ 特征：inner 为 <see cref="TimeoutException"/>）。</summary>
            PlatformTimeout,
            /// <summary>其余取消（不可判定为平台超时）。</summary>
            Other,
        }

        /// <summary>
        /// 依据异常形态判定"是否为平台超时"（net5+ 特征：inner 为 <see cref="TimeoutException"/>）。
        /// 用于 Polly 过滤谓词（无调用方 token 可用）。
        /// </summary>
        public static bool IsPlatformTimeout(Exception ex)
            => ex is TaskCanceledException { InnerException: TimeoutException };

        /// <summary>
        /// 三态归类（调用方上下文可达时使用，排除用户取消导致的误判）。
        /// </summary>
        public static Category Classify(TaskCanceledException ex, CancellationToken userToken)
        {
            if (userToken.IsCancellationRequested)
                return Category.UserCancelled;

            if (IsPlatformTimeout(ex))
                return Category.PlatformTimeout;

            return Category.Other;
        }
    }
}