import Link from "next/link";
import { getMeQuiet } from "@/lib/api-client";

/**
 * Menüdeki "Roller" bağlantısı (Spec 0023, C-3): yalnızca Süper Admin'e görünür; kural backend'dedir, panel yalnızca
 * gösterir. Layout'ta `Suspense` içinde çizilir: kendi bilgisini okumak sayfanın akışını ve "yükleniyor" durumunu
 * bekletmez (0004 AC-11).
 */
export async function RollerBaglantisi() {
  const me = await getMeQuiet();
  return me?.role.isSuperAdmin ? <Link href="/roller" className="hover:underline">Roller</Link> : null;
}
