import React, { createContext, useContext } from 'react';

// Configuração de cada sistema (Diárias, PJES...): nomes, menu, perfis e textos usados pelas telas comuns
// (layout, login, usuários, auditoria). Cada aplicação passa a sua em <SistemaProvider>.
const SistemaContext = createContext(null);

export function SistemaProvider({ valor, children }) {
  return <SistemaContext.Provider value={valor}>{children}</SistemaContext.Provider>;
}

export function useSistema() {
  const s = useContext(SistemaContext);
  if (!s) throw new Error('SistemaProvider ausente.');
  return s;
}

export function useRotuloPerfil() {
  const { perfis, outrosPerfis = [] } = useSistema();
  return (p) => [...perfis, ...outrosPerfis].find((x) => x.valor === p)?.rotulo || p;
}
