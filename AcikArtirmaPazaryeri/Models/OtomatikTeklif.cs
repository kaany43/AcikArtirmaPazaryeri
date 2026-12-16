using System.ComponentModel.DataAnnotations;

namespace AcikArtirmaPazaryeri.Models
{
    // Proxy teklif: alıcı ödemeye razı olduğu üst sınırı bir kere yazar,
    // sistem onun adına gerektiği kadar (en az artışla) teklif verir.
    // Bir kullanıcının bir müzayedede tek otomatik teklifi olur; yeniden kurunca üst sınır güncellenir.
    public class OtomatikTeklif
    {
        public int OtomatikTeklifId { get; set; }

        public int MuzayedeId { get; set; }
        public Muzayede Muzayede { get; set; } = null!;

        [Required]
        public string KullaniciId { get; set; } = string.Empty;
        public Kullanici Kullanici { get; set; } = null!;

        public decimal UstSinir { get; set; }

        // Aynı üst sınırı iki kişi koyduysa önce kuran kazanır.
        public DateTime OlusturmaZamani { get; set; } = DateTime.UtcNow;
    }
}
