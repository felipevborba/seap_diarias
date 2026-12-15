import React from 'react';
import { Link } from 'react-router-dom';
import api from '@seap/api';

// Configuração das telas comuns (pasta Seap.Web) para o PJES.
// Dois públicos: a Central (usuários da Carteira com perfil no PJES) e os policiais (acesso próprio, portal).
const CENTRAL = ['ADMIN', 'OPERADOR', 'CONSULTA'];
const PORTAL = ['POLICIAL', 'SUPERVISOR'];
export const ehPortal = (perfil) => PORTAL.includes(perfil);

export const SISTEMA = {
  sigla: 'PJES',
  subtitulo: 'Central de Custódia',
  titulo: 'PJES SEAP',
  rodape: 'PJES · Central de Custódia',
  inicio: (perfil) => (ehPortal(perfil) ? '/portal' : '/inicio'),
  sessao: '@PjesSeap',
  // Tenta a Central (Carteira) e, se não for, o acesso do policial.
  entrar: async (dados) => {
    const central = await api.login(dados);
    if (central.success) return central;
    const policial = await api.publico('/api/portal/login', dados);
    return policial.success || !central.message?.includes('PJES') ? policial : central;
  },
  textoLogin: 'Central de Custódia: mesmo CPF e senha da Carteira Funcional. Policial penal: CPF e a senha criada no primeiro acesso.',
  rodapeLogin: (
    <p className="mt-3 text-center">
      <Link to="/primeiro-acesso" className="font-body-md text-body-md text-primary font-semibold hover:underline">Primeiro acesso do policial</Link>
    </p>
  ),
  urlSenha: (perfil) => (ehPortal(perfil) ? '/api/portal/senha' : null),
  avisoSenha: (perfil) => (ehPortal(perfil) ? 'Esta senha vale só para o PJES.' : null),
  menu: [
    { secao: 'Operação', perfis: CENTRAL },
    { para: '/inicio', icone: 'home', rotulo: 'Início', perfis: CENTRAL },
    { para: '/escala', icone: 'calendar_month', rotulo: 'Escala', perfis: CENTRAL },
    { para: '/custodias', icone: 'local_hospital', rotulo: 'Custódias', perfis: CENTRAL },
    { para: '/reforcos', icone: 'group_add', rotulo: 'Reforços', perfis: CENTRAL },
    { para: '/cotas', icone: 'request_quote', rotulo: 'Cotas e teto', perfis: CENTRAL },
    { para: '/controle-datas', icone: 'event_note', rotulo: 'Controle de datas', perfis: CENTRAL },
    { para: '/fiscalizacao', icone: 'policy', rotulo: 'Fiscalização e outros', perfis: CENTRAL },
    { para: '/relatorios', icone: 'summarize', rotulo: 'Relatórios', perfis: CENTRAL },
    { secao: 'Comunicação', perfis: CENTRAL },
    { para: '/avisos', icone: 'campaign', rotulo: 'Avisos', perfis: CENTRAL },
    { para: '/sobreaviso', icone: 'nights_stay', rotulo: 'Sobreaviso', perfis: CENTRAL },
    { secao: 'Cadastros', perfis: CENTRAL },
    { para: '/policiais', icone: 'badge', rotulo: 'Policiais', perfis: CENTRAL },
    { para: '/bloqueios', icone: 'block', rotulo: 'Bloqueios', perfis: CENTRAL },
    { para: '/detentos', icone: 'person_search', rotulo: 'Detentos', perfis: CENTRAL },
    { para: '/locais', icone: 'domain', rotulo: 'Hospitais e fóruns', perfis: CENTRAL },
    { para: '/regioes', icone: 'map', rotulo: 'Regiões de atuação', perfis: CENTRAL },
    { para: '/modalidades', icone: 'payments', rotulo: 'Modalidades e valores', perfis: CENTRAL },
    { para: '/gerencias', icone: 'account_tree', rotulo: 'Gerências', perfis: CENTRAL },
    { secao: 'Administração', perfis: ['ADMIN'] },
    { para: '/usuarios', icone: 'group', rotulo: 'Usuários e Acessos', perfis: ['ADMIN'] },
    { para: '/auditoria', icone: 'history', rotulo: 'Auditoria', perfis: ['ADMIN'] },
    // Portal do policial
    { para: '/portal', icone: 'home', rotulo: 'Início', perfis: PORTAL, exato: true },
    { para: '/portal/datas', icone: 'event_available', rotulo: 'Lançar datas', perfis: PORTAL },
    { para: '/portal/vagas', icone: 'campaign', rotulo: 'Vagas emergenciais', perfis: PORTAL },
    { para: '/portal/escalas', icone: 'fact_check', rotulo: 'Minhas escalas', perfis: PORTAL },
    { para: '/portal/escala', icone: 'calendar_month', rotulo: 'Escala publicada', perfis: PORTAL },
    { para: '/portal/avisos', icone: 'notifications', rotulo: 'Avisos', perfis: PORTAL },
    { para: '/portal/reforcos', icone: 'group_add', rotulo: 'Reforços da unidade', perfis: ['SUPERVISOR'] },
  ],
  perfis: [
    { valor: 'ADMIN', rotulo: 'Administrador', descricao: 'Central de Custódia: tudo, inclusive usuários, cotas e cadastros' },
    { valor: 'OPERADOR', rotulo: 'Operador', descricao: 'Central de Custódia: custódias, escalas e reforços' },
    { valor: 'CONSULTA', rotulo: 'Consulta', descricao: 'Apenas consulta e relatórios' },
  ],
  outrosPerfis: [{ valor: 'POLICIAL', rotulo: 'Policial penal' }, { valor: 'SUPERVISOR', rotulo: 'Supervisor da unidade' }],
  auditoria: {
    entidades: {
      escala: 'Escala', aviso: 'Aviso', sobreaviso: 'Sobreaviso', disponibilidade: 'Disponibilidade', publicacao: 'Publicação da escala', cota: 'Cota', teto_mensal: 'Teto mensal', modalidade: 'Modalidade', valor: 'Valor do PJES', gerencia: 'Gerência', unidade_gerencia: 'Unidade da gerência',
      custodia: 'Custódia', detento: 'Detento', policial: 'Policial (PJES)', bloqueio: 'Bloqueio',
      regiao: 'Região de atuação', local: 'Hospital ou fórum', usuario_perfil: 'Acesso de usuário', usuario: 'Usuário',
    },
    linkRaiz: (a) => (a.raizEntidade === 'custodia' ? { para: `/custodias/${a.raizId}`, rotulo: `Custódia nº ${a.raizId}` } : null),
  },
};
