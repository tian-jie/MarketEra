import type { App } from 'vue'
import {
  Alert, Aside, Button, Card, Content, Empty, Form, FormItem, Header, Input,
  Layout, Menu, MenuItem, Popconfirm, Select, Space, Table,
} from 'tdesign-vue-next'

const plugins = [
  Alert, Aside, Button, Card, Content, Empty, Form, FormItem, Header, Input,
  Layout, Menu, MenuItem, Popconfirm, Select, Space, Table,
]

export function installTDesign(app: App) {
  for (const plugin of plugins) app.use(plugin)
}
