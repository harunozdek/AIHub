import type { Metadata } from "next";
import { listLogSources } from "@/lib/api-client";
import { KaynakListesi } from "./kaynak-listesi";

export const metadata: Metadata = { title: "AIHub — Log kaynakları" };

/**
 * "Log kaynakları" ekranı (Spec 0017): API anahtarıyla log gönderen uygulamalar. Veri sunucuda okunur; ekran
 * kendiliğinden yenilenmez, işlemlerden sonra yeniden doğrulanır (E-6). Okuma arızasında "yeniden dene" (error.tsx).
 */
export default async function LogKaynaklariPage() {
  const result = await listLogSources("/log-kaynaklari");
  if (!result.ok) {
    throw new Error("Log kaynakları okunamadı.");
  }
  return <KaynakListesi kaynaklar={result.data} />;
}
