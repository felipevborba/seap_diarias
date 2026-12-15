import React from 'react';
import api from '@seap/api';
import { Selo } from '@seap/components/ui';
import { useDados } from '@seap/lib/useDados';

export const SITUACOES = [
  { valor: 'INTERNADO', rotulo: 'Internado', cor: 'azul' },
  { valor: 'ALTA', rotulo: 'Alta médica', cor: 'verde' },
  { valor: 'OBITO', rotulo: 'Óbito', cor: 'vermelho' },
  { valor: 'ALVARA', rotulo: 'Alvará de soltura', cor: 'neutro' },
  { valor: 'DOMICILIAR', rotulo: 'Prisão domiciliar', cor: 'amarelo' },
];

export function SeloSituacao({ situacao }) {
  const s = SITUACOES.find((x) => x.valor === situacao);
  return <Selo cor={s?.cor}>{s?.rotulo || situacao}</Selo>;
}

export const PLANTOES = [
  { valor: 'A', rotulo: 'Plantão A' },
  { valor: 'B', rotulo: 'Plantão B' },
  { valor: 'C', rotulo: 'Plantão C' },
  { valor: 'D', rotulo: 'Plantão D' },
  { valor: 'DIARISTA', rotulo: 'Diarista' },
];
export const rotuloPlantao = (p) => PLANTOES.find((x) => x.valor === p)?.rotulo || '—';

/** Hospitais ativos (para cadastro, transferência e filtros). */
export const useHospitais = () => useDados('/api/cadastros/locais', { tipo: 'HOSPITAL', somenteAtivos: true }).dados || [];

export const TURNOS = [{ valor: 'DIA', rotulo: 'Dia' }, { valor: 'NOITE', rotulo: 'Noite' }];
export const rotuloTurno = (t) => (t === 'NOITE' ? 'Noite' : 'Dia');
export const TIPOS_EVENTO = { CUSTODIA: 'Custódia', APRESENTACAO: 'Apresentação', REFORCO: 'Reforço' };
export const TIPOS_REFORCO = [
  { valor: 'OUTROS', rotulo: 'Reforço de plantão / outros' },
  { valor: 'APRESENTACAO', rotulo: 'Reforço de apresentação' },
  { valor: 'SAUDE', rotulo: 'Reforço de saúde' },
];
export const rotuloTipoReforco = (t) => TIPOS_REFORCO.find((x) => x.valor === t)?.rotulo || t;
const SITUACOES_ESCALA = { ESCALADO: ['Escalado', 'verde'], SUBSTITUIDO: ['Substituído', 'neutro'], FALTA: ['Falta', 'vermelho'], CANCELADO: ['Cancelado', 'neutro'] };
export function SeloEscala({ item }) {
  if (item.situacao === 'ESCALADO' && !item.servidorId) return <Selo cor="amarelo">{item.vagaAtiva ? 'Vaga aberta (visível)' : 'Vaga aberta (oculta)'}</Selo>;
  const [rotulo, cor] = SITUACOES_ESCALA[item.situacao] || [item.situacao, 'neutro'];
  return <Selo cor={cor}>{rotulo}</Selo>;
}

/** Descrição curta do evento de uma linha de escala (custódia, apresentação ou reforço). */
export const descreverEvento = (e) => {
  if (e.tipo === 'REFORCO') return `Reforço · ${e.unidade || ''}`;
  if (!TIPOS_EVENTO[e.tipo]) return `${e.modalidade || e.tipo}${e.motivo ? ` · ${e.motivo}` : ''}`;
  return `${TIPOS_EVENTO[e.tipo]} · ${e.localSigla || e.local || ''}${e.detento ? ` · ${e.detento}` : ''}`;
};

const iso = (d) => `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`;
export const isoMais = (dias) => { const d = new Date(); d.setDate(d.getDate() + dias); return iso(d); };
export const inicioMesIso = () => { const d = new Date(); return iso(new Date(d.getFullYear(), d.getMonth(), 1)); };
export const fimMesIso = () => { const d = new Date(); return iso(new Date(d.getFullYear(), d.getMonth() + 1, 0)); };

/** Busca de policial para autocompletes (Central ou supervisor no portal). */
export const buscarPolicial = (url = '/api/policiais/buscar') => async (termo) => {
  const r = await api.get(url, { termo });
  return r.success ? r.data : [];
};
