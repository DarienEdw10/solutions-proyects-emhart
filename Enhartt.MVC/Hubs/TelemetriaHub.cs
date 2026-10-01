using Microsoft.AspNetCore.SignalR;

namespace Enhartt.Web.Hubs
{
    public class TelemetriaHub : Hub
    {
        // Los clientes (navegador) se suscriben automáticamente
        public async Task SuscribirACelda(string idMaquina)
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, $"Celda_{idMaquina}");
        }

        public async Task DesuscribirDeCelda(string idMaquina)
        {
            await Groups.RemoveFromGroupAsync(Context.ConnectionId, $"Celda_{idMaquina}");
        }
    }
}