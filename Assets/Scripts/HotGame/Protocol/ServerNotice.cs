namespace Game.HotUpdate.Client.Protocol
{
    /// <summary>直接将服务器公告作为游戏事件传递，协议字段由 protoc 生成。</summary>
    public sealed partial class ServerNotice : Game.Framework.Event.IMessage
    {
    }
}
