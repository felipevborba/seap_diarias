import React from 'react';
import { Navigate, useRoutes } from 'react-router-dom';
import Layout from '@seap/components/layout/Layout';
import { AvisoProvider } from '@seap/components/ui';
import Login from '@seap/pages/Login';
import Usuarios from '@seap/pages/Usuarios';
import Auditoria from '@seap/pages/Auditoria';
import { SistemaProvider } from '@seap/sistema';
import { SISTEMA } from './sistema';
import Painel from './pages/Painel';
import Diarias from './pages/Diarias';
import DiariaForm from './pages/DiariaForm';
import DiariaDetalhe from './pages/DiariaDetalhe';
import Relatorios from './pages/Relatorios';
import Analises from './pages/Analises';
import Servidores from './pages/Servidores';
import TabelaValores from './pages/TabelaValores';
import Regioes from './pages/Regioes';
import Cargos from './pages/Cargos';
import Lotacoes from './pages/Lotacoes';

const rotas = [
  // Área pública: somente o login.
  { index: true, element: <Login /> },
  // Área de gestão (exige sessão).
  {
    element: <Layout />,
    children: [
      { path: '/painel', element: <Painel /> },
      { path: '/diarias', element: <Diarias /> },
      { path: '/diarias/nova', element: <DiariaForm /> },
      { path: '/diarias/:id', element: <DiariaDetalhe /> },
      { path: '/diarias/:id/editar', element: <DiariaForm /> },
      { path: '/relatorios', element: <Relatorios /> },
      { path: '/analises', element: <Analises /> },
      { path: '/servidores', element: <Servidores /> },
      { path: '/tabela-valores', element: <TabelaValores /> },
      { path: '/regioes', element: <Regioes /> },
      { path: '/cargos', element: <Cargos /> },
      { path: '/lotacoes', element: <Lotacoes /> },
      { path: '/usuarios', element: <Usuarios /> },
      { path: '/auditoria', element: <Auditoria /> },
    ],
  },
  { path: '*', element: <Navigate to="/" replace /> },
];

export default function App() {
  return <SistemaProvider valor={SISTEMA}><AvisoProvider>{useRoutes(rotas)}</AvisoProvider></SistemaProvider>;
}
