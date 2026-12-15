import React from 'react';
import { Navigate, useRoutes } from 'react-router-dom';
import Layout from '@seap/components/layout/Layout';
import { AvisoProvider } from '@seap/components/ui';
import Login from '@seap/pages/Login';
import Usuarios from '@seap/pages/Usuarios';
import Auditoria from '@seap/pages/Auditoria';
import { SistemaProvider } from '@seap/sistema';
import { SISTEMA } from './sistema';
import Escala from './pages/Escala';
import Cotas from './pages/Cotas';
import Reforcos from './pages/Reforcos';
import ControleDatas from './pages/ControleDatas';
import PrimeiroAcesso from './pages/PrimeiroAcesso';
import EscalaImpressao from './pages/EscalaImpressao';
import ReforcosImpressao from './pages/ReforcosImpressao';
import Modalidades from './pages/Modalidades';
import Gerencias from './pages/Gerencias';
import GerencialImpressao from './pages/GerencialImpressao';
import MapaCustodiasImpressao from './pages/MapaCustodiasImpressao';
import InformativoImpressao from './pages/InformativoImpressao';
import RelatoriosPjes from './pages/RelatoriosPjes';
import { Avisos, Fiscalizacoes, Sobreaviso } from './pages/Comunicacao';
import { EscalaPublicada, LancarDatas, MinhasEscalas, PortalInicio, Vagas } from './pages/portal/Portal';
import Inicio from './pages/Inicio';
import Custodias from './pages/Custodias';
import CustodiaDetalhe from './pages/CustodiaDetalhe';
import Policiais from './pages/Policiais';
import Bloqueios from './pages/Bloqueios';
import Detentos from './pages/Detentos';
import Locais from './pages/Locais';
import Regioes from './pages/Regioes';

const rotas = [
  { index: true, element: <Login /> },
  { path: '/primeiro-acesso', element: <PrimeiroAcesso /> },
  // Impressão sem o layout (cabeçalho e menu não saem no PDF).
  { path: '/escala/imprimir', element: <EscalaImpressao /> },
  { path: '/portal/escala/imprimir', element: <EscalaImpressao portal /> },
  { path: '/reforcos/imprimir', element: <ReforcosImpressao /> },
  { path: '/relatorios/gerencial/imprimir', element: <GerencialImpressao /> },
  { path: '/custodias/mapa/imprimir', element: <MapaCustodiasImpressao /> },
  { path: '/portal/reforcos/imprimir', element: <ReforcosImpressao portal /> },
  { path: '/informativo/imprimir', element: <InformativoImpressao /> },
  { path: '/portal/informativo/imprimir', element: <InformativoImpressao portal /> },
  {
    element: <Layout />,
    children: [
      { path: '/inicio', element: <Inicio /> },
      { path: '/escala', element: <Escala /> },
      { path: '/reforcos', element: <Reforcos /> },
      { path: '/cotas', element: <Cotas /> },
      { path: '/controle-datas', element: <ControleDatas /> },
      { path: '/fiscalizacao', element: <Fiscalizacoes /> },
      { path: '/relatorios', element: <RelatoriosPjes /> },
      { path: '/avisos', element: <Avisos /> },
      { path: '/sobreaviso', element: <Sobreaviso /> },
      { path: '/portal/avisos', element: <Avisos portal /> },
      { path: '/portal', element: <PortalInicio /> },
      { path: '/portal/datas', element: <LancarDatas /> },
      { path: '/portal/vagas', element: <Vagas /> },
      { path: '/portal/escalas', element: <MinhasEscalas /> },
      { path: '/portal/escala', element: <EscalaPublicada /> },
      { path: '/portal/reforcos', element: <Reforcos portal /> },
      { path: '/custodias', element: <Custodias /> },
      { path: '/custodias/:id', element: <CustodiaDetalhe /> },
      { path: '/policiais', element: <Policiais /> },
      { path: '/bloqueios', element: <Bloqueios /> },
      { path: '/detentos', element: <Detentos /> },
      { path: '/locais', element: <Locais /> },
      { path: '/regioes', element: <Regioes /> },
      { path: '/modalidades', element: <Modalidades /> },
      { path: '/gerencias', element: <Gerencias /> },
      { path: '/usuarios', element: <Usuarios /> },
      { path: '/auditoria', element: <Auditoria /> },
    ],
  },
  { path: '*', element: <Navigate to="/" replace /> },
];

export default function App() {
  return <SistemaProvider valor={SISTEMA}><AvisoProvider>{useRoutes(rotas)}</AvisoProvider></SistemaProvider>;
}
