import { createApp } from 'vue'
import 'tdesign-vue-next/es/style/index.css'
import App from './App.vue'
import { router } from './router'
import { installTDesign } from './tdesign'
import './style.css'

const app = createApp(App)
installTDesign(app)
app.use(router).mount('#app')
