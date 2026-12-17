namespace AcikArtirmaPazaryeri.Models
{
    // Takip listesi: kullanıcının yıldızladığı ilanlar. Anahtar (KullaniciId, MuzayedeId).
    public class Favori
    {
        public string KullaniciId { get; set; } = string.Empty;
        public Kullanici Kullanici { get; set; } = null!;

        public int MuzayedeId { get; set; }
        public Muzayede Muzayede { get; set; } = null!;

        public DateTime EklenmeZamani { get; set; } = DateTime.UtcNow;
    }
}
