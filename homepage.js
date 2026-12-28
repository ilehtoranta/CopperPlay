const copy = document.querySelector('#copy');
const command = document.querySelector('.command code');
const feedback = document.querySelector('#feedback');
let clearFeedback;

if (navigator.clipboard?.writeText) {
  copy.hidden = false;
  copy.addEventListener('click', async () => {
    try {
      await navigator.clipboard.writeText(command.textContent);
      feedback.textContent = 'Copied';
    } catch {
      window.getSelection().selectAllChildren(command);
      feedback.textContent = 'Command selected. Copy it manually.';
    }
    clearTimeout(clearFeedback);
    clearFeedback = setTimeout(() => { feedback.textContent = ''; }, 2500);
  });
}

const frames = document.querySelectorAll('.screen img');
const controls = document.querySelector('.frames');
const [previous, next] = controls.querySelectorAll('button');
const counter = document.querySelector('#position');
const description = document.querySelector('#description');
let current = 0;

function showFrame(index) {
  frames[current].hidden = true;
  current = (index + frames.length) % frames.length;
  frames[current].hidden = false;
  counter.textContent = `${current + 1} / ${frames.length}`;
  description.textContent = ' ' + frames[current].alt;
}

previous.addEventListener('click', () => showFrame(current - 1));
next.addEventListener('click', () => showFrame(current + 1));
showFrame(0);
controls.hidden = false;
