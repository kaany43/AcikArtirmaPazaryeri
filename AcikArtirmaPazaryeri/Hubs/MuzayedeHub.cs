using Microsoft.AspNetCore.SignalR;

namespace AcikArtirmaPazaryeri.Hubs
{
    // Detay sayfası açılınca tarayıcı bu hub'a bağlanır ve o müzayedenin grubuna katılır.
    // Yeni teklif, süre uzatması gibi olaylar TeklifServisi'nden o gruba gönderilir; fiyat özeti genel gruba da gider.
    public class MuzayedeHub : Hub
    {
        public static string GrupAdi(int muzayedeId) => $"muzayede-{muzayedeId}";

        // Ana sayfa ve liste bütün ilanların tekliflerini tek gruptan dinler.
        public const string GenelGrup = "genel";

        public Task GeneleKatil()
        {
            return Groups.AddToGroupAsync(Context.ConnectionId, GenelGrup);
        }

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
