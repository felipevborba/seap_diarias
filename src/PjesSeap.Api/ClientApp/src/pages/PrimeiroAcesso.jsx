import React, { useState } from 'react';
import { Link, useNavigate } from 'react-router-dom';
import api, { salvarSessao } from '@seap/api';
import { Alerta, Campo, Icone } from '@seap/components/ui';
import CampoData from '@seap/components/ui/CampoData';
import { mascaraCpf } from '@seap/lib/formato';

// Primeiro acesso do policial ao portal: confere CPF, matrícula e data de nascimento do cadastro da Carteira e cria a senha.
export default function PrimeiroAcesso() {
  const navigate = useNavigate();
  const [form, setForm] = useState({ cpf: '', matricula: '', dataNascimento: '', senha: '', confirmacao: '' });
  const [erro, setErro] = useState('');
  const [enviando, setEnviando] = useState(false);
  const set = (k) => (e) => setForm({ ...form, [k]: k === 'cpf' ? mascaraCpf(e.target.value) : e.target.value });

  const enviar = async (e) => {
    e.preventDefault();
    setErro('');
    if (form.senha !== form.confirmacao) { setErro('A confirmação não é igual à senha.'); return; }
    setEnviando(true);
    const r = await api.publico('/api/portal/primeiro-acesso', { cpf: form.cpf, matricula: form.matricula, dataNascimento: form.dataNascimento, novaSenha: form.senha });
    setEnviando(false);
    if (!r.success) { setErro(r.message); return; }
    salvarSessao(r.data);
    navigate('/portal', { replace: true });
  };

  return (
    <div className="bg-background text-on-surface min-h-screen flex flex-col justify-center items-center px-4 py-10">
      <main className="w-full max-w-[440px]">
        <div className="flex flex-col items-center mb-6">
          <img alt="Brasão da Polícia Penal de Pernambuco" className="w-16 h-auto mb-3" src="/brasao-policia-penal-pe.png" />
          <h1 className="font-headline-lg-mobile text-headline-lg-mobile text-primary text-center">Primeiro acesso</h1>
          <p className="font-body-md text-body-md text-on-surface-variant text-center">Policial penal: confirme seus dados do cadastro e crie a sua senha do PJES.</p>
        </div>
        <form onSubmit={enviar} className="bg-surface-card rounded-xl border border-outline-variant shadow-md p-padding-card flex flex-col gap-form-element-gap">
          <Alerta>{erro}</Alerta>
          <Campo rotulo="CPF *"><input className="campo tabular" required inputMode="numeric" autoComplete="username" value={form.cpf} onChange={set('cpf')} placeholder="000.000.000-00" /></Campo>
          <Campo rotulo="Matrícula *"><input className="campo tabular" required value={form.matricula} onChange={set('matricula')} placeholder="Ex.: 1234567/01" /></Campo>
          <Campo rotulo="Data de nascimento *"><CampoData required value={form.dataNascimento} onChange={set('dataNascimento')} /></Campo>
          <Campo rotulo="Senha *" dica="Mínimo 8 caracteres, com letras e números"><input type="password" className="campo" required minLength={8} autoComplete="new-password" value={form.senha} onChange={set('senha')} /></Campo>
          <Campo rotulo="Confirme a senha *"><input type="password" className="campo" required minLength={8} autoComplete="new-password" value={form.confirmacao} onChange={set('confirmacao')} /></Campo>
          <button type="submit" className="btn-primario w-full !py-3" disabled={enviando}><Icone nome="key" /> {enviando ? 'Conferindo...' : 'Criar senha e entrar'}</button>
          <p className="text-center font-label-md text-label-md text-on-surface-variant">Os dados não conferem? Procure a Central de Custódia para atualizar o cadastro.</p>
        </form>
        <p className="mt-4 text-center"><Link to="/" className="font-body-md text-body-md text-primary font-semibold hover:underline">Voltar ao login</Link></p>
      </main>
    </div>
  );
}
