// -----------------------------------------------------------------------
//  作者：Mud Studio  版权所有 (c) Mud Studio 2026
//  Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规的要求。
//  Mud.HttpUtils 项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
// -----------------------------------------------------------------------

namespace Mud.HttpUtils
{
    /// <summary>
    /// 内容可重放性提示 —— 标记 <see cref="System.Net.Http.HttpContent"/> 的请求体能否被安全地"读取后再次发送"。
    /// </summary>
    /// <remarks>
    /// 请求体捕获与诊断读取会在发送前先消耗一次请求体流；若内容不可重放，读取会耗尽底层一次性源流，导致随后发送空或截断的请求体。
    /// 未实现本接口的内容视为交由读取端按可寻址性复位判定；自定义非可重放内容请实现本接口并返回 <c>false</c>，否则捕获将跳过该请求体。
    /// </remarks>
    internal interface IRequestContentReplayHint
    {
        /// <summary>
        /// <c>true</c> = 可安全读取（读取端 seek 复位重放，或内容自身可重序列化）；
        /// <c>false</c> = 不可重放，读取端在捕获时应跳过该请求体以保护数据完整性。
        /// </summary>
        bool IsReplayable { get; }
    }
}