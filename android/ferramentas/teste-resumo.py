"""Contrato de saída da ferramenta usada pelo Actions, com XMLs de teste isolados."""
from pathlib import Path
import subprocess
import sys
from tempfile import TemporaryDirectory
import unittest


class ResumoTeste(unittest.TestCase):
    def executar(self, casos, esperado):
        with TemporaryDirectory() as tmp:
            pasta = Path(tmp)
            xml = pasta / 'suite.xml'
            saida = pasta / 'saida.txt'
            xml.write_text(
                f'<testsuite tests="{len(casos)}" skipped="{casos.count("skipped")}" '
                f'failures="{casos.count("failure")}" errors="{casos.count("error")}">' +
                ''.join(f'<testcase name="t{i}">' + (f'<{tag}/>' if tag else '') + '</testcase>'
                        for i, tag in enumerate(casos)) + '</testsuite>', encoding='utf-8')
            p = subprocess.run([sys.executable, str(Path(__file__).with_name('resumo-testes.py')),
                                'Controle', str(saida), str(xml)], capture_output=True, text=True, timeout=10)
            self.assertEqual('', p.stderr)
            texto = saida.read_text(encoding='utf-8')
            print(f'{casos}: retorno={p.returncode}\n{texto}', flush=True)
            self.assertEqual(texto, p.stdout)
            self.assertEqual(esperado, p.returncode)
            return texto

    def test_todos_ignorados_nao_sao_sucesso(self):
        self.assertIn('nenhum teste rodou', self.executar(['skipped', 'skipped'], 1))

    def test_um_executado_e_um_ignorado(self):
        self.assertIn('1 passaram, 0 falharam, 1 ignorados', self.executar(['', 'skipped'], 0))

    def test_falha_e_erro_nao_sao_sucesso(self):
        self.assertIn('2 falharam', self.executar(['failure', 'error'], 1))


if __name__ == '__main__':
    unittest.main(verbosity=2)
