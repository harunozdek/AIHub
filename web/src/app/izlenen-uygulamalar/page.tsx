import type { Metadata } from "next";
import { listMonitoredApps } from "@/lib/api-client";
import { ekranUygulamasi } from "@/lib/health";
import { EklemePenceresi } from "./ekleme-penceresi";
import { UygulamaListesi } from "./uygulama-listesi";

export const metadata: Metadata = { title: "AIHub — İzlenen uygulamalar" };

/**
 * "İzlenen uygulamalar" ekranı (Spec 0005, R-2, AC-10; Spec 0012; Spec 0014; Spec 0016). Başlık satırı ve liste; ekleme
 * başlık satırındaki + düğmesiyle açılan penceredir (Spec 0016, CB-2, CB-3). İlk veri burada, sunucuda okunur: ilk
 * açılışın yükleniyor ve hata ("yeniden dene") durumları 0005'teki gibidir (Spec 0012, PB-4). Liste "Durum dağılımı",
 * "Ayakta" ve "Down" bölümleriyle ve 10 sn'lik güncellemeyle istemcide çizilir (`UygulamaListesi`). Ekleyen ve son
 * değiştiren ekrana taşınmaz (Spec 0012, CB-3).
 */
export default async function IzlenenUygulamalarPage() {
  const result = await listMonitoredApps("/izlenen-uygulamalar");
  if (!result.ok) {
    // Hata sınırı "yeniden dene" gösterir (error.tsx).
    throw new Error("İzlenen uygulamalar okunamadı.");
  }

  return (
    <>
      {/* Başlık satırı: başlık, başarı mesajı ve + düğmesi (Spec 0016, CB-2, E-2). */}
      <div className="mb-4 flex flex-wrap items-center justify-between gap-x-3">
        <h1 className="text-xl font-semibold">İzlenen uygulamalar</h1>
        <EklemePenceresi />
      </div>
      <UygulamaListesi ilk={result.data.map(ekranUygulamasi)} />
    </>
  );
}
