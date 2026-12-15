import { useDados } from '@seap/lib/useDados';

export * from '@seap/lib/useDados';

export const useTipos = (somenteAtivos = false) => useDados('/api/cadastros/tipos', { somenteAtivos }).dados || [];
export const useCargos = (somenteAtivos = false) => useDados('/api/cadastros/cargos', { somenteAtivos }).dados || [];
export const useRegioes = () => useDados('/api/cadastros/regioes').dados || [];
