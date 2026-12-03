using SimCore.Components;
using SimCore.Infra;
using DomainWorld = SimCore.Domain.WorldCore;

namespace SimCore.World
{
    /// <summary>N-012a 装饰物命令路由(C1 → WorldCore 请求事件);实体无碰撞语义。</summary>
    public sealed partial class SimEngine
    {
        /// <summary>PlaceDecor(41)/RotateDecor(42)/RemoveDecor(43)。</summary>
        private bool RouteDecor(in SimCommand cmd)
        {
            switch (cmd.Type)
            {
                case CommandIds.PlaceDecor: RoutePlaceDecor(cmd); return true;
                case CommandIds.RotateDecor: RouteRotateDecor(cmd); return true;
                case CommandIds.RemoveDecor: RouteRemoveDecor(cmd); return true;
                default: return false;
            }
        }

        /// <summary>PlaceDecor:payload 低 16 位 = 装饰句柄,bit16-23 = 朝向。</summary>
        private void RoutePlaceDecor(in SimCommand cmd)
        {
            ushort decorRef = (ushort)(cmd.Payload & 0xFFFF);
            byte rotation = (byte)((cmd.Payload >> 16) & 0xFF);
            var payload = new DomainWorld.DecorPlacePayload(new Cell(cmd.A, cmd.B), decorRef,
                rotation, cmd.Actor);
            uint h = _arena.Alloc(payload);
            _bus.Publish(SimEvent.Directed(EventIds.DecorPlaceRequest, default, cmd.Actor,
                Fp32.Zero, h));
        }

        /// <summary>RotateDecor:payload 低 8 位 = 目标朝向。</summary>
        private void RouteRotateDecor(in SimCommand cmd)
        {
            var payload = new DomainWorld.DecorRotatePayload(new Cell(cmd.A, cmd.B),
                (byte)(cmd.Payload & 0xFF), cmd.Actor);
            uint h = _arena.Alloc(payload);
            _bus.Publish(SimEvent.Directed(EventIds.DecorRotateRequest, default, cmd.Actor,
                Fp32.Zero, h));
        }

        /// <summary>RemoveDecor:按 footprint 内任意一格定位。</summary>
        private void RouteRemoveDecor(in SimCommand cmd)
        {
            var payload = new DomainWorld.DecorRemovePayload(new Cell(cmd.A, cmd.B), cmd.Actor);
            uint h = _arena.Alloc(payload);
            _bus.Publish(SimEvent.Directed(EventIds.DecorRemoveRequest, default, cmd.Actor,
                Fp32.Zero, h));
        }
    }
}
