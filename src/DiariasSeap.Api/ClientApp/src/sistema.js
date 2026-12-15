// Configuração das telas comuns (pasta Seap.Web) para as Diárias.
export const SISTEMA = {
  sigla: 'SEAP',
  subtitulo: 'Gestão de Diárias',
  titulo: 'SISDIÁRIAS SEAP',
  nomeModulo: 'Diárias',
  rodape: 'Sistema de Diárias',
  inicio: '/painel',
  sessao: '@DiariasSeap',
  // Menu por perfil: ADMIN vê tudo; OPERADOR lança; CONSULTA só consulta.
  menu: [
    { secao: 'Operação' },
    { para: '/painel', icone: 'dashboard', rotulo: 'Painel' },
    { para: '/diarias', icone: 'flight_takeoff', rotulo: 'Diárias', exato: true },
    { para: '/diarias/nova', icone: 'add_circle', rotulo: 'Lançar Diária', perfis: ['ADMIN', 'OPERADOR'] },
    { para: '/relatorios', icone: 'monitoring', rotulo: 'Relatórios' },
    { para: '/analises', icone: 'insights', rotulo: 'Análises' },
    { secao: 'Cadastros' },
    { para: '/servidores', icone: 'badge', rotulo: 'Servidores' },
    { para: '/lotacoes', icone: 'domain', rotulo: 'Lotações' },
    { para: '/tabela-valores', icone: 'payments', rotulo: 'Tabela de Valores' },
    { para: '/regioes', icone: 'map', rotulo: 'Regiões' },
    { para: '/cargos', icone: 'work', rotulo: 'Cargos', perfis: ['ADMIN'] },
    { secao: 'Administração', perfis: ['ADMIN'] },
    { para: '/usuarios', icone: 'group', rotulo: 'Usuários e Acessos', perfis: ['ADMIN'] },
    { para: '/auditoria', icone: 'history', rotulo: 'Auditoria', perfis: ['ADMIN'] },
  ],
  perfis: [
    { valor: 'ADMIN', rotulo: 'Administrador', descricao: 'Tudo, inclusive usuários, valores e cadastros de apoio' },
    { valor: 'OPERADOR', rotulo: 'Operador', descricao: 'Lança, edita e exclui diárias; mantém servidores' },
    { valor: 'CONSULTA', rotulo: 'Consulta', descricao: 'Apenas consulta, relatórios e exportação' },
  ],
  auditoria: {
    entidades: {
      diaria: 'Diária', diaria_periodo: 'Período de diária', servidor: 'Servidor', valor_diaria: 'Tabela de valores',
      tipo_diaria: 'Tipo de diária', cargo: 'Cargo', regiao: 'Região', usuario_perfil: 'Acesso de usuário', usuario: 'Usuário',
    },
    linkRaiz: (a) => (a.raizEntidade === 'diaria' ? { para: `/diarias/${a.raizId}`, rotulo: `Diária nº ${a.raizId}` } : null),
  },
};
