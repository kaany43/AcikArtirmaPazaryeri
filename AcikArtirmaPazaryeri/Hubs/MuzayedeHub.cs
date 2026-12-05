using Microsoft.AspNetCore.SignalR;

namespace AcikArtirmaPazaryeri.Hubs
{
    // Detay sayfası açılınca tarayıcı bu hub'a bağlanır ve o müzayedenin grubuna katılır.
    // Yeni teklif, süre uzatması gibi olaylar TeklifServisi'nden sadece o gruba gönderilir.
    public class MuzayedeHub : Hub
    {
        public static string GrupAdi(int muzayedeId) => $"muzayede-{muzayedeId}";

        public Task MuzayedeyeKatil(int muzayedeId)
        {
            return Groups.AddToGroupAsync(Context.ConnectionId, GrupAdi(muzayedeId));
        }

        public Task MuzayededenAyril(int muzayedeId)
        {
            return Groups.RemoveFromGroupAsync(Context.ConnectionId, GrupAdi(muzayedeId));
        }

        // Geri sayımı eşitlemek için: tarayıcı kendi saatiyle sunucu saati arasındaki farkı bundan hesaplar.
        public DateTime SunucuSaati()
        {
            return DateTime.UtcNow;
        }
    }
}
