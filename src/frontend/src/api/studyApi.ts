import { apiFetch, ApiRequestError } from "./client";
import type { Sample } from "../signal/signalModel";
import type { EventMarker } from "../signal/markers";
import type { FilterConfig } from "./filterApi";
import type { CropRange } from "../signal/signalModel";

/** Estudio guardado: señal original + marcadores + filtro + recorte. */
export interface SavedStudy {
  signal: { samples: Sample[]; fs?: number };
  markers: EventMarker[];
  filter: FilterConfig | null;
  crop: CropRange | null;
  savedAt?: string;
  /** Nombre visible en el historial (si falta, el backend arma uno con la fecha). */
  name?: string;
  /** Id en el historial (lo asigna el backend). */
  id?: number;
}

/** Entrada del historial de estudios (sin la señal). */
export interface StudySummary {
  id: number;
  name: string;
  savedAt: string;
  sampleCount: number;
}

/** Respuesta de guardar: el estudio quedó agregado al historial. */
export interface SaveStudyResult {
  id: number;
  name: string;
  savedAt: string;
}

/** Devuelve null ante un 404 NOT_FOUND; re-lanza cualquier otro error. */
async function orNull<T>(request: Promise<T>): Promise<T | null> {
  try {
    return await request;
  } catch (e) {
    if (e instanceof ApiRequestError && e.apiError.code === "NOT_FOUND")
      return null;
    throw e;
  }
}

/** Restaura el estudio guardado más reciente, o null si no hay ninguno (404). */
export function getStudy(): Promise<SavedStudy | null> {
  return orNull(apiFetch<SavedStudy>("/api/study"));
}

/** Historial de estudios guardados, del más reciente al más antiguo. */
export function listStudies(): Promise<StudySummary[]> {
  return apiFetch<StudySummary[]>("/api/studies");
}

/** Restaura un estudio puntual del historial, o null si ya no existe. */
export function getStudyById(id: number): Promise<SavedStudy | null> {
  return orNull(apiFetch<SavedStudy>(`/api/studies/${id}`));
}

/** Borra un estudio del historial. */
export async function deleteStudy(id: number): Promise<void> {
  await apiFetch<void>(`/api/studies/${id}`, { method: "DELETE" });
}

/**
 * Guarda el estudio como una entrada NUEVA del historial. Se invoca SOLO por
 * acción explícita "Guardar" (Principio III, FR-016/017).
 */
export function saveStudy(study: SavedStudy): Promise<SaveStudyResult> {
  return apiFetch<SaveStudyResult>("/api/study", {
    method: "PUT",
    body: JSON.stringify(study),
  });
}
