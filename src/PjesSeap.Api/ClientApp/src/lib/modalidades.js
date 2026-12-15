import { useEffect, useState } from 'react';
import api from '@seap/api';

// Modalidades do PJES (cadastradas pela administração). Carregadas uma vez por sessão da página; a tela de
// modalidades chama recarregarModalidades() depois de salvar.

let cache = null;
let promessa = null;
const ouvintes = new Set();

function carregar() {
  promessa ??= api.get('/api/modalidades').then((r) => {
    if (!r.success) { promessa = null; return cache || []; }
    cache = r.data;
    ouvintes.forEach((f) => f(cache));
    return cache;
  });
  return promessa;
}

export function recarregarModalidades() {
  promessa = null;
  return carregar();
}

/** Lista de modalidades ({ codigo, nome, nomePlural, comportamento, ativa, ordem, valorVigente }). */
export function useModalidades() {
  const [lista, setLista] = useState(cache || []);
  useEffect(() => {
    ouvintes.add(setLista);
    if (!cache) carregar().then(setLista);
    return () => ouvintes.delete(setLista);
  }, []);
  return lista;
}

const PADRAO = { CUSTODIA: 'Custódia hospitalar', APRESENTACAO: 'Apresentação judicial', REFORCO: 'Reforço/segurança', FISCALIZACAO: 'Fiscalização' };

export const nomeModalidade = (lista, codigo) => lista.find((m) => m.codigo === codigo)?.nome || PADRAO[codigo] || codigo;
export const pluralModalidade = (lista, codigo) => lista.find((m) => m.codigo === codigo)?.nomePlural || nomeModalidade(lista, codigo);

export const COMPORTAMENTOS = {
  CUSTODIA: 'Escala da Central por custodiado e hospital',
  APRESENTACAO: 'Escala da Central por fórum',
  REFORCO: 'Lançado pelo supervisor, dentro da cota da unidade',
  AVULSO: 'Lançado direto pela Central (data, turno, policial e motivo)',
};
